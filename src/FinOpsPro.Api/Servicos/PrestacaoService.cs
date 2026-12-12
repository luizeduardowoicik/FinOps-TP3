using System.Security.Claims;
using FinOpsPro.Api.Dtos;
using FinOpsPro.Api.Seguranca;
using FinOpsPro.Data;
using FinOpsPro.Data.Domain;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Api.Servicos;

public class PrestacaoService(FinOpsDbContext db, CambioService cambio, CalendarioService calendario)
{
    /// <summary>Prazo do acerto (reembolso/devolução) após a finalização, em dias úteis.</summary>
    public const int PrazoAcertoDiasUteis = 5;

    public async Task<IReadOnlyList<PrestacaoResumoDto>> ListarAsync(ClaimsPrincipal user, string? escopo, CancellationToken ct)
    {
        var uid = user.UsuarioId();
        var aprovador = user.IsInRole(Perfis.Aprovador);
        var financeiro = user.IsInRole(Perfis.Financeiro);
        var q = db.Prestacoes.AsNoTracking();

        q = (escopo ?? "minhas").ToLowerInvariant() switch
        {
            "minhas" => q.Where(p => p.SolicitanteId == uid),
            "pendentes" => q.Where(p => p.SolicitanteId != uid &&
                                       ((aprovador && p.Status == StatusPrestacao.Enviada) ||
                                        (financeiro && p.Status == StatusPrestacao.Aprovada))),
            "todas" when user.EhGestor() => q,
            "todas" => throw new AcessoNegadoException("Somente aprovador ou financeiro podem ver todas as prestações."),
            _ => throw new EntradaInvalidaException("Escopo inválido. Use: minhas, pendentes ou todas.")
        };

        return await q.OrderByDescending(p => p.CriadoEm)
            .Select(p => new PrestacaoResumoDto(
                p.Id, p.Codigo, p.Titulo, p.Solicitante!.Nome, p.Status.ToString(),
                p.Adiantamento != null ? p.Adiantamento.Codigo : null,
                p.TotalDespesasBrl, p.ValorAdiantadoBrl, p.SaldoBrl, p.Despesas.Count, p.CriadoEm, p.EnviadaEm))
            .ToListAsync(ct);
    }

    public async Task<PrestacaoDetalheDto> ObterAsync(int id, ClaimsPrincipal user, CancellationToken ct)
    {
        var p = await db.Prestacoes.AsNoTracking().IncluirTudo().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Prestação {id} não encontrada.");
        GarantirVisivel(p, user);
        return await DetalheAsync(p, ct);
    }

    public async Task<PrestacaoDetalheDto> CriarAsync(int uid, NovaPrestacaoRequest req, CancellationToken ct)
    {
        var solicitante = await db.UsuarioAsync(uid, ct);

        Adiantamento? adiantamento = null;
        if (req.AdiantamentoId is { } adtId)
        {
            adiantamento = await db.Adiantamentos.Include(a => a.Viagem).Include(a => a.PrestacaoContas)
                               .FirstOrDefaultAsync(a => a.Id == adtId, ct)
                           ?? throw new NaoEncontradoException($"Adiantamento {adtId} não encontrado.");
            if (adiantamento.PrestacaoContas is not null)
                throw new RegraNegocioException("ADIANTAMENTO_JA_PRESTADO",
                    $"O adiantamento {adiantamento.Codigo} já está vinculado à prestação {adiantamento.PrestacaoContas.Codigo}.");
        }

        Viagem? viagem = null;
        if (req.ViagemId is { } viagemId)
            viagem = await db.Viagens.FirstOrDefaultAsync(v => v.Id == viagemId, ct)
                     ?? throw new NaoEncontradoException($"Viagem {viagemId} não encontrada.");

        var codigo = await Suporte.ProximoCodigoAsync(db.Prestacoes.Select(p => p.Codigo), "PC", calendario.Hoje().Year, ct);
        var prestacao = new PrestacaoContas(codigo, req.Titulo, solicitante, adiantamento, viagem);
        db.Prestacoes.Add(prestacao);
        await db.SaveChangesAsync(ct);

        db.RegistrarHistorico(nameof(PrestacaoContas), prestacao.Id, null, prestacao.Status, uid);
        await db.SaveChangesAsync(ct);
        return await RecarregarAsync(prestacao.Id, ct);
    }

    /// <summary>
    /// Lança a despesa: consulta a PTAX da data da despesa (regra de fim de semana/feriado),
    /// registra taxa + data da taxa, converte para BRL e aplica a política da categoria.
    /// </summary>
    public async Task<PrestacaoDetalheDto> AdicionarDespesaAsync(int id, int uid, NovaDespesaRequest req, CancellationToken ct)
    {
        var p = await CarregarParaEdicaoAsync(id, uid, ct);
        var hoje = calendario.Hoje();
        if (req.DataDespesa > hoje)
            throw new RegraNegocioException("DESPESA_DATA_FUTURA", "A data da despesa não pode ser futura.");
        if (p.Viagem is not null && !p.Viagem.Contem(req.DataDespesa))
            throw new RegraNegocioException("DESPESA_FORA_DA_VIAGEM",
                $"A data {req.DataDespesa:dd/MM/yyyy} está fora do período da viagem ({p.Viagem.DataInicio:dd/MM/yyyy} a {p.Viagem.DataFim:dd/MM/yyyy}).");

        var categoria = await db.Categorias.Include(c => c.Politicas).FirstOrDefaultAsync(c => c.Id == req.CategoriaId, ct)
                        ?? throw new NaoEncontradoException($"Categoria {req.CategoriaId} não encontrada.");
        var centro = await db.CentrosCusto.FirstOrDefaultAsync(c => c.Id == req.CentroCustoId, ct)
                     ?? throw new NaoEncontradoException($"Centro de custo {req.CentroCustoId} não encontrado.");

        var tagIds = (req.TagIds ?? []).Distinct().ToArray();
        var tags = await db.Tags.Where(t => tagIds.Contains(t.Id)).ToListAsync(ct);
        if (tags.Count != tagIds.Length) throw new EntradaInvalidaException("Uma ou mais tags informadas não existem.");

        // Integração externa: PTAX na data da despesa.
        var cotacao = await cambio.ObterAsync(req.Moeda, req.DataDespesa, ct);

        var despesa = new Despesa(categoria, centro, cotacao.Moeda, req.DataDespesa, req.ValorOriginal, req.Descricao,
            cotacao.Cotacao, cotacao.Taxa, cotacao.DataTaxa, cotacao.DescricaoRegra,
            categoria.PoliticaVigenteEm(req.DataDespesa), req.Justificativa, hoje);
        despesa.DefinirTags(tags);
        if (req.Comprovante is not null) despesa.RegistrarComprovante(CriarComprovante(req.Comprovante));

        p.AdicionarDespesa(despesa);
        await db.SaveChangesAsync(ct);
        return await RecarregarAsync(p.Id, ct);
    }

    public async Task<PrestacaoDetalheDto> RegistrarComprovanteAsync(int id, int despesaId, int uid, ComprovanteRequest req, CancellationToken ct)
    {
        var p = await CarregarParaEdicaoAsync(id, uid, ct);
        var despesa = p.Despesas.FirstOrDefault(d => d.Id == despesaId)
                      ?? throw new NaoEncontradoException($"Despesa {despesaId} não pertence à prestação {p.Codigo}.");

        var novo = CriarComprovante(req);
        if (despesa.Comprovante is { } antigo)
        {
            db.Comprovantes.Remove(antigo);
            await db.SaveChangesAsync(ct);
        }
        despesa.RegistrarComprovante(novo);
        await db.SaveChangesAsync(ct);
        return await RecarregarAsync(p.Id, ct);
    }

    public async Task<PrestacaoDetalheDto> RemoverDespesaAsync(int id, int despesaId, int uid, CancellationToken ct)
    {
        var p = await CarregarParaEdicaoAsync(id, uid, ct);
        var despesa = p.Despesas.FirstOrDefault(d => d.Id == despesaId)
                      ?? throw new NaoEncontradoException($"Despesa {despesaId} não pertence à prestação {p.Codigo}.");
        p.RemoverDespesa(despesa);
        db.Despesas.Remove(despesa);
        await db.SaveChangesAsync(ct);
        return await RecarregarAsync(p.Id, ct);
    }

    public async Task<PrestacaoDetalheDto> EnviarAsync(int id, int uid, CancellationToken ct)
    {
        var p = await CarregarAsync(id, ct);
        var usuario = await db.UsuarioAsync(uid, ct);
        var anterior = p.Status;
        p.Enviar(usuario, calendario.AgoraUtc());
        db.RegistrarHistorico(nameof(PrestacaoContas), p.Id, anterior, p.Status, uid);
        await db.SaveChangesAsync(ct);
        return await RecarregarAsync(p.Id, ct);
    }

    public async Task<PrestacaoDetalheDto> AprovarAsync(int id, int uid, string? comentario, CancellationToken ct)
    {
        var p = await CarregarAsync(id, ct);
        var aprovador = await db.UsuarioAsync(uid, ct);
        var anterior = p.Status;
        p.Aprovar(aprovador, comentario, calendario.AgoraUtc());
        db.RegistrarHistorico(nameof(PrestacaoContas), p.Id, anterior, p.Status, uid, comentario);
        await db.SaveChangesAsync(ct);
        return await RecarregarAsync(p.Id, ct);
    }

    public async Task<PrestacaoDetalheDto> RejeitarAsync(int id, int uid, string? comentario, CancellationToken ct)
    {
        var p = await CarregarAsync(id, ct);
        var aprovador = await db.UsuarioAsync(uid, ct);
        var anterior = p.Status;
        p.Rejeitar(aprovador, comentario ?? "", calendario.AgoraUtc());
        db.RegistrarHistorico(nameof(PrestacaoContas), p.Id, anterior, p.Status, uid, comentario);
        await db.SaveChangesAsync(ct);
        return await RecarregarAsync(p.Id, ct);
    }

    /// <summary>Financeiro finaliza: reconcilia, baixa o adiantamento e gera o acerto com vencimento.</summary>
    public async Task<PrestacaoDetalheDto> FinalizarAsync(int id, int uid, CancellationToken ct)
    {
        var p = await CarregarAsync(id, ct);
        var financeiro = await db.UsuarioAsync(uid, ct);
        var vencimento = await calendario.AdicionarDiasUteisAsync(calendario.Hoje(), PrazoAcertoDiasUteis, ct);
        var anterior = p.Status;
        var adiantamentoAnterior = p.Adiantamento?.Status;

        var pagamento = p.Finalizar(financeiro, vencimento, calendario.AgoraUtc());

        db.RegistrarHistorico(nameof(PrestacaoContas), p.Id, anterior, p.Status, uid,
            pagamento is null ? "Saldo zero: sem acerto." : $"{pagamento.Tipo} de R$ {pagamento.ValorBrl:N2} vence em {pagamento.DataVencimento:dd/MM/yyyy}");
        if (p.Adiantamento is not null)
            db.RegistrarHistorico(nameof(Adiantamento), p.Adiantamento.Id, adiantamentoAnterior, p.Adiantamento.Status, uid, $"Prestação {p.Codigo}");
        await db.SaveChangesAsync(ct);
        return await RecarregarAsync(p.Id, ct);
    }

    // ---------------- auxiliares ----------------

    internal static void GarantirVisivel(PrestacaoContas p, ClaimsPrincipal user)
    {
        if (p.SolicitanteId != user.UsuarioId() && !user.EhGestor())
            throw new AcessoNegadoException("Você não tem acesso a esta prestação de contas.");
    }

    private async Task<PrestacaoContas> CarregarAsync(int id, CancellationToken ct) =>
        await db.Prestacoes.IncluirTudo().FirstOrDefaultAsync(p => p.Id == id, ct)
        ?? throw new NaoEncontradoException($"Prestação {id} não encontrada.");

    private async Task<PrestacaoContas> CarregarParaEdicaoAsync(int id, int uid, CancellationToken ct)
    {
        var p = await CarregarAsync(id, ct);
        if (p.SolicitanteId != uid) throw new AcessoNegadoException("Somente o solicitante pode alterar a prestação.");
        if (!p.PodeEditar)
            throw new RegraNegocioException("PRESTACAO_BLOQUEADA", $"A prestação {p.Codigo} está {p.Status} e não pode ser alterada.");
        return p;
    }

    private async Task<PrestacaoDetalheDto> RecarregarAsync(int id, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var p = await db.Prestacoes.AsNoTracking().IncluirTudo().FirstAsync(x => x.Id == id, ct);
        return await DetalheAsync(p, ct);
    }

    private async Task<PrestacaoDetalheDto> DetalheAsync(PrestacaoContas p, CancellationToken ct)
    {
        var hoje = calendario.Hoje();
        var historico = await db.Historicos.AsNoTracking()
            .Where(h => h.Entidade == nameof(PrestacaoContas) && h.EntidadeId == p.Id)
            .OrderBy(h => h.CriadoEm)
            .Select(h => new HistoricoDto(h.StatusAnterior, h.StatusNovo, h.Usuario!.Nome, h.Observacao, h.CriadoEm))
            .ToListAsync(ct);

        return new PrestacaoDetalheDto(
            p.Id, p.Codigo, p.Titulo, p.SolicitanteId, p.Solicitante?.Nome ?? "", p.Status.ToString(), p.PodeEditar,
            p.Adiantamento?.ToDto(hoje), p.Viagem?.ToDto(),
            p.TotalDespesasBrl, p.ValorAdiantadoBrl, p.SaldoBrl,
            p.Despesas.OrderBy(d => d.DataDespesa).ThenBy(d => d.Id).Select(d => d.ToDto()).ToList(),
            p.Aprovacoes.OrderBy(a => a.DecididoEm)
                .Select(a => new AprovacaoDto(a.Aprovador?.Nome ?? "", a.Decisao.ToString(), a.Comentario, a.DecididoEm)).ToList(),
            historico,
            p.Pagamentos.Select(pg => pg.ToDto(hoje)).ToList(),
            p.CriadoEm, p.EnviadaEm, p.DecididaEm, p.FinalizadaEm);
    }

    private static Comprovante CriarComprovante(ComprovanteRequest r) => r.Tipo switch
    {
        "NotaFiscal" => new NotaFiscal(r.NumeroDocumento, r.DataEmissao, r.ValorDocumento,
            r.ChaveAcesso ?? "", r.CnpjEmitente ?? "", r.RazaoSocialEmitente ?? ""),
        "Recibo" => new Recibo(r.NumeroDocumento, r.DataEmissao, r.ValorDocumento,
            r.NomePrestador ?? "", r.DocumentoPrestador, string.IsNullOrWhiteSpace(r.PaisEmissao) ? "BR" : r.PaisEmissao),
        _ => throw new EntradaInvalidaException("Tipo de comprovante inválido. Use Recibo ou NotaFiscal.")
    };
}
