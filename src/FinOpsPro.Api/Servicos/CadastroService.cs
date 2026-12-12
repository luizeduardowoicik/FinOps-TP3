using System.Security.Claims;
using FinOpsPro.Api.Dtos;
using FinOpsPro.Api.Seguranca;
using FinOpsPro.Data;
using FinOpsPro.Data.Domain;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Api.Servicos;

/// <summary>Cadastros de apoio: categorias (CRUD), viagens, listas para formulários, painel e pagamentos.</summary>
public class CadastroService(FinOpsDbContext db, CalendarioService calendario)
{
    // ---------------- Categorias (CRUD completo) ----------------

    public async Task<IReadOnlyList<CategoriaDto>> ListarCategoriasAsync(CancellationToken ct)
    {
        var hoje = calendario.Hoje();
        var categorias = await db.Categorias.AsNoTracking().Include(c => c.Politicas).OrderBy(c => c.Nome).ToListAsync(ct);
        var usos = await db.Despesas.GroupBy(d => d.CategoriaDespesaId)
            .Select(g => new { g.Key, Qtd = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Qtd, ct);
        return categorias.Select(c => ToDto(c, hoje, usos.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<CategoriaDto> ObterCategoriaAsync(int id, CancellationToken ct)
    {
        var c = await db.Categorias.AsNoTracking().Include(x => x.Politicas).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Categoria {id} não encontrada.");
        var usos = await db.Despesas.CountAsync(d => d.CategoriaDespesaId == id, ct);
        return ToDto(c, calendario.Hoje(), usos);
    }

    public async Task<CategoriaDto> CriarCategoriaAsync(CategoriaRequest req, CancellationToken ct)
    {
        var nome = req.Nome.Trim();
        if (await db.Categorias.AnyAsync(c => c.Nome == nome, ct))
            throw new RegraNegocioException("CATEGORIA_DUPLICADA", $"Já existe a categoria {nome}.");

        var categoria = new CategoriaDespesa(nome, req.Descricao);
        if (!req.Ativa) categoria.Atualizar(nome, req.Descricao, false);
        categoria.DefinirPolitica(req.LimitePorItemBrl, req.ComprovanteObrigatorioAcimaBrl, calendario.Hoje());
        db.Categorias.Add(categoria);
        await db.SaveChangesAsync(ct);
        return ToDto(categoria, calendario.Hoje(), 0);
    }

    /// <summary>Atualiza a categoria. Se os limites mudarem, cria nova política vigente a partir de hoje (o histórico é mantido).</summary>
    public async Task<CategoriaDto> AtualizarCategoriaAsync(int id, CategoriaRequest req, CancellationToken ct)
    {
        var categoria = await db.Categorias.Include(c => c.Politicas).FirstOrDefaultAsync(c => c.Id == id, ct)
                        ?? throw new NaoEncontradoException($"Categoria {id} não encontrada.");
        var nome = req.Nome.Trim();
        if (await db.Categorias.AnyAsync(c => c.Nome == nome && c.Id != id, ct))
            throw new RegraNegocioException("CATEGORIA_DUPLICADA", $"Já existe a categoria {nome}.");

        var hoje = calendario.Hoje();
        categoria.Atualizar(nome, req.Descricao, req.Ativa);
        var atual = categoria.PoliticaVigenteEm(hoje);
        if (atual is null || atual.LimitePorItemBrl != req.LimitePorItemBrl || atual.ComprovanteObrigatorioAcimaBrl != req.ComprovanteObrigatorioAcimaBrl)
            categoria.DefinirPolitica(req.LimitePorItemBrl, req.ComprovanteObrigatorioAcimaBrl, hoje);

        await db.SaveChangesAsync(ct);
        return ToDto(categoria, hoje, await db.Despesas.CountAsync(d => d.CategoriaDespesaId == id, ct));
    }

    public async Task ExcluirCategoriaAsync(int id, CancellationToken ct)
    {
        var categoria = await db.Categorias.Include(c => c.Politicas).FirstOrDefaultAsync(c => c.Id == id, ct)
                        ?? throw new NaoEncontradoException($"Categoria {id} não encontrada.");
        var usos = await db.Despesas.CountAsync(d => d.CategoriaDespesaId == id, ct);
        if (usos > 0)
            throw new RegraNegocioException("CATEGORIA_EM_USO",
                $"A categoria {categoria.Nome} tem {usos} despesa(s) e não pode ser excluída. Desative-a (Ativa = false).");
        db.Categorias.Remove(categoria);
        await db.SaveChangesAsync(ct);
    }

    private static CategoriaDto ToDto(CategoriaDespesa c, DateOnly hoje, int usos)
    {
        var p = c.PoliticaVigenteEm(hoje);
        return new CategoriaDto(c.Id, c.Nome, c.Descricao, c.Ativa, p?.LimitePorItemBrl, p?.ComprovanteObrigatorioAcimaBrl, p?.VigenteDesde, usos);
    }

    // ---------------- Listas para formulários e viagens ----------------

    public async Task<CadastrosDto> ListasAsync(int uid, CancellationToken ct) => new(
        await db.Categorias.AsNoTracking().Where(c => c.Ativa).OrderBy(c => c.Nome).Select(c => new ItemDto(c.Id, c.Nome)).ToListAsync(ct),
        await db.CentrosCusto.AsNoTracking().Where(c => c.Ativo).OrderBy(c => c.Codigo).Select(c => new CentroCustoDto(c.Id, c.Codigo, c.Nome)).ToListAsync(ct),
        await db.Moedas.AsNoTracking().Where(m => m.Ativa).OrderBy(m => m.Codigo).Select(m => new MoedaDto(m.Codigo, m.Nome, m.Simbolo)).ToListAsync(ct),
        await db.Tags.AsNoTracking().OrderBy(t => t.Nome).Select(t => new ItemDto(t.Id, t.Nome)).ToListAsync(ct),
        await db.Viagens.AsNoTracking().Where(v => v.SolicitanteId == uid).OrderByDescending(v => v.DataInicio)
            .Select(v => new ViagemDto(v.Id, v.Titulo, v.Destino, v.Pais, v.DataInicio, v.DataFim, v.Finalidade)).ToListAsync(ct));

    public async Task<ViagemDto> CriarViagemAsync(int uid, NovaViagemRequest req, CancellationToken ct)
    {
        var usuario = await db.UsuarioAsync(uid, ct);
        var viagem = new Viagem(usuario, req.Titulo, req.Destino, req.Pais, req.DataInicio, req.DataFim, req.Finalidade);
        db.Viagens.Add(viagem);
        await db.SaveChangesAsync(ct);
        return viagem.ToDto();
    }

    // ---------------- Pagamentos (vencimentos) ----------------

    public async Task<IReadOnlyList<PagamentoDto>> ListarPagamentosAsync(string? status, CancellationToken ct)
    {
        var hoje = calendario.Hoje();
        var q = db.Pagamentos.AsNoTracking()
            .Include(p => p.Colaborador).Include(p => p.Adiantamento).Include(p => p.PrestacaoContas)
            .AsQueryable();
        q = (status ?? "todos").ToLowerInvariant() switch
        {
            "pendentes" => q.Where(p => p.Status == StatusPagamento.Pendente),
            "vencidos" => q.Where(p => p.Status == StatusPagamento.Pendente && p.DataVencimento < hoje),
            "liquidados" => q.Where(p => p.Status == StatusPagamento.Liquidado),
            "todos" => q,
            _ => throw new EntradaInvalidaException("Status inválido. Use: todos, pendentes, vencidos ou liquidados.")
        };
        var lista = await q.OrderBy(p => p.Status).ThenBy(p => p.DataVencimento).ToListAsync(ct);
        return lista.Select(p => p.ToDto(hoje)).ToList();
    }

    public async Task<PagamentoDto> LiquidarAsync(int id, int uid, DateOnly? data, CancellationToken ct)
    {
        var p = await db.Pagamentos.Include(x => x.Colaborador).Include(x => x.Adiantamento).Include(x => x.PrestacaoContas)
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoEncontradoException($"Pagamento {id} não encontrado.");
        if (p.ColaboradorId == uid)
            throw new RegraNegocioException("SEGREGACAO_FUNCOES", "Você não pode liquidar um pagamento do qual é o colaborador.");
        var hoje = calendario.Hoje();
        var anterior = p.Status;
        p.Liquidar(data ?? hoje, hoje);
        db.RegistrarHistorico(nameof(Pagamento), p.Id, anterior, p.Status, uid);
        await db.SaveChangesAsync(ct);
        return p.ToDto(hoje);
    }

    // ---------------- Painel ----------------

    public async Task<PainelDto> PainelAsync(ClaimsPrincipal user, CancellationToken ct)
    {
        var uid = user.UsuarioId();
        var hoje = calendario.Hoje();
        var aprovador = user.IsInRole(Perfis.Aprovador);
        var financeiro = user.IsInRole(Perfis.Financeiro);

        var meusAbertos = await db.Adiantamentos.CountAsync(a => a.SolicitanteId == uid &&
            (a.Status == StatusAdiantamento.Solicitado || a.Status == StatusAdiantamento.Aprovado || a.Status == StatusAdiantamento.Pago), ct);
        var meusVencidos = await db.Adiantamentos.CountAsync(a => a.SolicitanteId == uid &&
            a.Status == StatusAdiantamento.Pago && a.DataLimitePrestacao < hoje, ct);
        var rascunhos = await db.Prestacoes.CountAsync(p => p.SolicitanteId == uid &&
            (p.Status == StatusPrestacao.Rascunho || p.Status == StatusPrestacao.Rejeitada), ct);

        var aprovacoes = !aprovador ? 0
            : await db.Prestacoes.CountAsync(p => p.SolicitanteId != uid && p.Status == StatusPrestacao.Enviada, ct)
              + await db.Adiantamentos.CountAsync(a => a.SolicitanteId != uid && a.Status == StatusAdiantamento.Solicitado, ct);
        var paraFinalizar = !financeiro ? 0 : await db.Prestacoes.CountAsync(p => p.SolicitanteId != uid && p.Status == StatusPrestacao.Aprovada, ct);
        var paraPagar = !financeiro ? 0 : await db.Adiantamentos.CountAsync(a => a.SolicitanteId != uid && a.Status == StatusAdiantamento.Aprovado, ct);

        var qPag = db.Pagamentos.AsNoTracking().Where(p => p.Status == StatusPagamento.Pendente);
        if (!financeiro) qPag = qPag.Where(p => p.ColaboradorId == uid);
        var pendentes = await qPag.CountAsync(ct);
        var vencidos = await qPag.CountAsync(p => p.DataVencimento < hoje, ct);
        var proximos = await qPag.Include(p => p.Colaborador).Include(p => p.PrestacaoContas).Include(p => p.Adiantamento)
            .OrderBy(p => p.DataVencimento).Take(5).ToListAsync(ct);

        return new PainelDto(meusAbertos, meusVencidos, rascunhos, aprovacoes, paraFinalizar, paraPagar,
            pendentes, vencidos, proximos.Select(p => p.ToDto(hoje)).ToList());
    }
}
