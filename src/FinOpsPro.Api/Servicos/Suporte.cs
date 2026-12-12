using System.Security.Claims;
using FinOpsPro.Data;
using FinOpsPro.Data.Domain;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Api.Servicos;

/// <summary>Login falhou (401).</summary>
public class NaoAutenticadoException(string mensagem) : Exception(mensagem);

internal static class Suporte
{
    public static async Task<Usuario> UsuarioAsync(this FinOpsDbContext db, int id, CancellationToken ct) =>
        await db.Usuarios.FirstOrDefaultAsync(u => u.Id == id && u.Ativo, ct)
        ?? throw new AcessoNegadoException("Usuário não encontrado ou inativo.");

    public static void RegistrarHistorico(this FinOpsDbContext db, string entidade, int id, object? de, object para, int usuarioId, string? obs = null) =>
        db.Historicos.Add(new HistoricoStatus(entidade, id, de?.ToString(), para.ToString()!, usuarioId, obs));

    public static bool EhGestor(this ClaimsPrincipal u) => u.IsInRole(Perfis.Aprovador) || u.IsInRole(Perfis.Financeiro);

    /// <summary>Próximo código sequencial no ano: PREFIXO-AAAA-0001.</summary>
    public static async Task<string> ProximoCodigoAsync(IQueryable<string> codigos, string prefixo, int ano, CancellationToken ct)
    {
        var inicio = $"{prefixo}-{ano}-";
        var ultimo = await codigos.Where(c => c.StartsWith(inicio)).OrderByDescending(c => c).FirstOrDefaultAsync(ct);
        var seq = ultimo is not null && int.TryParse(ultimo[inicio.Length..], out var n) ? n + 1 : 1;
        return $"{inicio}{seq:0000}";
    }

    public static IQueryable<PrestacaoContas> IncluirTudo(this IQueryable<PrestacaoContas> q) => q
        .Include(p => p.Solicitante)
        .Include(p => p.Viagem)
        .Include(p => p.Adiantamento).ThenInclude(a => a!.Moeda)
        .Include(p => p.Adiantamento).ThenInclude(a => a!.Solicitante)
        .Include(p => p.Adiantamento).ThenInclude(a => a!.Viagem)
        .Include(p => p.Despesas).ThenInclude(d => d.Categoria)
        .Include(p => p.Despesas).ThenInclude(d => d.CentroCusto)
        .Include(p => p.Despesas).ThenInclude(d => d.Moeda)
        .Include(p => p.Despesas).ThenInclude(d => d.CotacaoCambio)
        .Include(p => p.Despesas).ThenInclude(d => d.Comprovante)
        .Include(p => p.Despesas).ThenInclude(d => d.Tags)
        .Include(p => p.Aprovacoes).ThenInclude(a => a.Aprovador)
        .Include(p => p.Pagamentos).ThenInclude(pg => pg.Colaborador)
        .AsSplitQuery();

    public static IQueryable<Adiantamento> IncluirTudo(this IQueryable<Adiantamento> q) => q
        .Include(a => a.Solicitante)
        .Include(a => a.Viagem)
        .Include(a => a.Moeda)
        .Include(a => a.PrestacaoContas);
}
