using System.Security.Claims;
using FinOpsPro.Api.Dtos;
using FinOpsPro.Api.Seguranca;
using FinOpsPro.Data;
using FinOpsPro.Data.Domain;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Api.Servicos;

public class AdiantamentoService(FinOpsDbContext db, CambioService cambio, CalendarioService calendario)
{
    /// <summary>Prazo para prestar contas após o fim da viagem (dias úteis).</summary>
    public const int PrazoPrestacaoDiasUteis = 10;

    /// <summary>Prazo quando o adiantamento não tem viagem (dias úteis após o pagamento).</summary>
    public const int PrazoSemViagemDiasUteis = 20;

    public async Task<IReadOnlyList<AdiantamentoDto>> ListarAsync(ClaimsPrincipal user, string? escopo, CancellationToken ct)
    {
        var uid = user.UsuarioId();
        var q = db.Adiantamentos.AsNoTracking().IncluirTudo();
        var aprovador = user.IsInRole(Perfis.Aprovador);
        var financeiro = user.IsInRole(Perfis.Financeiro);

        q = (escopo ?? "meus").ToLowerInvariant() switch
        {
            "meus" => q.Where(a => a.SolicitanteId == uid),
            "pendentes" => q.Where(a => a.SolicitanteId != uid &&
                                       ((aprovador && a.Status == StatusAdiantamento.Solicitado) ||
                                        (financeiro && a.Status == StatusAdiantamento.Aprovado))),
            "todos" when user.EhGestor() => q,
            "todos" => throw new AcessoNegadoException("Somente aprovador ou financeiro podem ver todos os adiantamentos."),
            _ => throw new EntradaInvalidaException("Escopo inválido. Use: meus, pendentes ou todos.")
        };

        var hoje = calendario.Hoje();
        var lista = await q.OrderByDescending(a => a.CriadoEm).ToListAsync(ct);
        return lista.Select(a => a.ToDto(hoje)).ToList();
    }

    public async Task<AdiantamentoDto> ObterAsync(int id, ClaimsPrincipal user, CancellationToken ct)
    {
        var a = await db.Adiantamentos.AsNoTracking().IncluirTudo().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Adiantamento {id} não encontrado.");
        if (a.SolicitanteId != user.UsuarioId() && !user.EhGestor())
            throw new AcessoNegadoException("Você não tem acesso a este adiantamento.");
        return a.ToDto(calendario.Hoje());
    }

    public async Task<AdiantamentoDto> CriarAsync(int uid, NovoAdiantamentoRequest req, CancellationToken ct)
    {
        var hoje = calendario.Hoje();
        var usuario = await db.UsuarioAsync(uid, ct);

        // Regra: quem tem adiantamento com prestação vencida não pode pedir outro.
        var vencidos = await db.Adiantamentos
            .Where(a => a.SolicitanteId == uid && a.Status == StatusAdiantamento.Pago && a.DataLimitePrestacao < hoje)
            .Select(a => a.Codigo).ToListAsync(ct);
        if (vencidos.Count > 0)
            throw new RegraNegocioException("ADIANTAMENTO_VENCIDO_PENDENTE",
                $"Preste contas do(s) adiantamento(s) vencido(s) antes de pedir outro: {string.Join(", ", vencidos)}.");

        var codigoMoeda = req.Moeda.Trim().ToUpperInvariant();
        var moeda = await db.Moedas.FirstOrDefaultAsync(m => m.Codigo == codigoMoeda && m.Ativa, ct)
                    ?? throw new NaoEncontradoException($"Moeda {codigoMoeda} não cadastrada.");

        Viagem? viagem = null;
        if (req.ViagemId is { } viagemId)
        {
            viagem = await db.Viagens.FirstOrDefaultAsync(v => v.Id == viagemId, ct)
                     ?? throw new NaoEncontradoException($"Viagem {viagemId} não encontrada.");
            var duplicado = await db.Adiantamentos.AnyAsync(a => a.ViagemId == viagemId && a.Status != StatusAdiantamento.Rejeitado, ct);
            if (duplicado)
                throw new RegraNegocioException("ADIANTAMENTO_DUPLICADO", "Já existe adiantamento em aberto para esta viagem.");
        }

        var codigo = await Suporte.ProximoCodigoAsync(db.Adiantamentos.Select(a => a.Codigo), "ADT", hoje.Year, ct);
        var adiantamento = new Adiantamento(codigo, usuario, moeda, req.Valor, req.Justificativa, viagem);
        db.Adiantamentos.Add(adiantamento);
        await db.SaveChangesAsync(ct);

        db.RegistrarHistorico(nameof(Adiantamento), adiantamento.Id, null, adiantamento.Status, uid);
        await db.SaveChangesAsync(ct);
        return adiantamento.ToDto(hoje);
    }

    public async Task<AdiantamentoDto> AprovarAsync(int id, int uid, string? comentario, CancellationToken ct)
    {
        var a = await CarregarAsync(id, ct);
        var aprovador = await db.UsuarioAsync(uid, ct);
        var anterior = a.Status;
        a.Aprovar(aprovador, comentario);
        db.RegistrarHistorico(nameof(Adiantamento), a.Id, anterior, a.Status, uid, comentario);
        await db.SaveChangesAsync(ct);
        return a.ToDto(calendario.Hoje());
    }

    public async Task<AdiantamentoDto> RejeitarAsync(int id, int uid, string? comentario, CancellationToken ct)
    {
        var a = await CarregarAsync(id, ct);
        var aprovador = await db.UsuarioAsync(uid, ct);
        var anterior = a.Status;
        a.Rejeitar(aprovador, comentario ?? "");
        db.RegistrarHistorico(nameof(Adiantamento), a.Id, anterior, a.Status, uid, comentario);
        await db.SaveChangesAsync(ct);
        return a.ToDto(calendario.Hoje());
    }

    /// <summary>
    /// Financeiro paga: busca a PTAX da data do pagamento (com a regra de fim de semana/feriado),
    /// converte para BRL e define o vencimento da prestação em dias úteis.
    /// </summary>
    public async Task<AdiantamentoDto> PagarAsync(int id, int uid, DateOnly? dataPagamento, CancellationToken ct)
    {
        var hoje = calendario.Hoje();
        var data = dataPagamento ?? hoje;
        if (data > hoje) throw new RegraNegocioException("PAGAMENTO_DATA_FUTURA", "A data do pagamento não pode ser futura.");

        var a = await CarregarAsync(id, ct);
        if (a.Status != StatusAdiantamento.Aprovado)
            throw new RegraNegocioException("STATUS_INVALIDO", $"Só é possível pagar adiantamento aprovado (status atual: {a.Status}).");
        var financeiro = await db.UsuarioAsync(uid, ct);

        var cotacao = await cambio.ObterAsync(a.Moeda!.Codigo, data, ct);

        var limite = a.Viagem is not null
            ? await calendario.AdicionarDiasUteisAsync(a.Viagem.DataFim > data ? a.Viagem.DataFim : data, PrazoPrestacaoDiasUteis, ct)
            : await calendario.AdicionarDiasUteisAsync(data, PrazoSemViagemDiasUteis, ct);

        var anterior = a.Status;
        a.RegistrarPagamento(financeiro, cotacao.Cotacao, cotacao.Taxa, cotacao.DataTaxa, cotacao.DescricaoRegra, data, limite);
        db.RegistrarHistorico(nameof(Adiantamento), a.Id, anterior, a.Status, uid,
            $"Taxa {cotacao.Taxa:N4} de {cotacao.DataTaxa:dd/MM/yyyy}; prestar contas até {limite:dd/MM/yyyy}");
        await db.SaveChangesAsync(ct);
        return a.ToDto(hoje);
    }

    private async Task<Adiantamento> CarregarAsync(int id, CancellationToken ct) =>
        await db.Adiantamentos.IncluirTudo().FirstOrDefaultAsync(a => a.Id == id, ct)
        ?? throw new NaoEncontradoException($"Adiantamento {id} não encontrado.");
}
