using System.Security.Claims;
using FinOpsPro.Api.Dtos;
using FinOpsPro.Data;
using FinOpsPro.Data.Domain;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Api.Servicos;

/// <summary>
/// Relatório de reconciliação adiantamento × despesas.
///
/// Saldo (BRL) = adiantado em BRL (taxa do pagamento) − Σ despesas em BRL (taxa de cada despesa).
/// Para despesas na mesma moeda do adiantamento, o relatório separa:
///   • saldo na moeda (adiantado − gasto, na moeda estrangeira);
///   • variação cambial = valor × (taxa da despesa − taxa do adiantamento).
/// Conferência: SaldoBRL = SaldoMoeda × taxaAdiantamento − variação − despesas em outras moedas.
/// </summary>
public class RelatorioService(FinOpsDbContext db, CalendarioService calendario)
{
    public async Task<ReconciliacaoDto> ReconciliacaoAsync(int prestacaoId, ClaimsPrincipal user, CancellationToken ct)
    {
        var p = await db.Prestacoes.AsNoTracking().IncluirTudo().FirstOrDefaultAsync(x => x.Id == prestacaoId, ct)
                ?? throw new NaoEncontradoException($"Prestação {prestacaoId} não encontrada.");
        PrestacaoService.GarantirVisivel(p, user);

        var hoje = calendario.Hoje();
        var a = p.Adiantamento;
        var taxaAdt = a?.TaxaAplicada;

        var linhas = p.Despesas
            .OrderBy(d => d.DataDespesa).ThenBy(d => d.Id)
            .Select(d =>
            {
                decimal? variacao = a is not null && taxaAdt is not null && d.MoedaId == a.MoedaId
                    ? Arred(d.ValorOriginal * (d.TaxaAplicada - taxaAdt.Value))
                    : null;
                return new LinhaReconciliacaoDto(d.DataDespesa, d.Descricao, d.Categoria?.Nome ?? "", d.Moeda?.Codigo ?? "",
                    d.ValorOriginal, d.TaxaAplicada, d.DataTaxa, d.RegraCambio, d.ValorBrl, variacao);
            })
            .ToList();

        var totalBrl = linhas.Sum(l => l.ValorBrl);
        var adiantadoBrl = a?.ValorBrl ?? 0m;
        var saldoBrl = adiantadoBrl - totalBrl;

        var mesmaMoeda = a is null ? new List<Despesa>() : p.Despesas.Where(d => d.MoedaId == a.MoedaId).ToList();
        var totalNaMoeda = mesmaMoeda.Sum(d => d.ValorOriginal);
        var saldoNaMoeda = (a?.ValorSolicitado ?? 0m) - totalNaMoeda;
        var variacaoTotal = linhas.Sum(l => l.VariacaoCambialBrl ?? 0m);
        var outrasMoedasBrl = a is null ? totalBrl : p.Despesas.Where(d => d.MoedaId != a.MoedaId).Sum(d => d.ValorBrl);

        // Conferência da reconciliação (tolerância de arredondamento: 1 centavo por linha + 2)
        var esperado = a is null || taxaAdt is null
            ? -totalBrl
            : Arred(saldoNaMoeda * taxaAdt.Value) - variacaoTotal - outrasMoedasBrl;
        var tolerancia = 0.01m * (linhas.Count + 2);
        var conferido = Math.Abs(esperado - saldoBrl) <= tolerancia;

        var resultado = saldoBrl switch
        {
            > 0 => "Devolução pelo colaborador",
            < 0 => "Reembolso ao colaborador",
            _ => "Quitado (sem acerto)"
        };

        var explicacao = $"Adiantado R$ {adiantadoBrl:N2} − despesas R$ {totalBrl:N2} = R$ {saldoBrl:N2} ({resultado.ToLowerInvariant()}).";
        if (a is not null && taxaAdt is not null && mesmaMoeda.Count > 0)
            explicacao += $" Em {a.Moeda?.Codigo}: adiantado {a.ValorSolicitado:N2} − gasto {totalNaMoeda:N2} = {saldoNaMoeda:N2}," +
                          $" que à taxa do adiantamento ({taxaAdt:N4}) valem R$ {Arred(saldoNaMoeda * taxaAdt.Value):N2}." +
                          $" A diferença entre a taxa do adiantamento e as taxas das despesas gera variação cambial de R$ {variacaoTotal:N2}.";
        if (outrasMoedasBrl != 0 && a is not null)
            explicacao += $" Despesas em outras moedas: R$ {outrasMoedasBrl:N2}.";

        var acerto = p.Pagamentos.Where(pg => pg.Tipo != TipoPagamento.Adiantamento).Select(pg => pg.ToDto(hoje)).FirstOrDefault();

        return new ReconciliacaoDto(
            p.Codigo, p.Titulo, p.Solicitante?.Nome ?? "", p.Status.ToString(), calendario.AgoraUtc(),
            a?.Codigo, a?.Moeda?.Codigo, a?.ValorSolicitado ?? 0m, taxaAdt, a?.DataTaxa, a?.RegraCambio, adiantadoBrl,
            linhas, totalBrl, totalNaMoeda, saldoNaMoeda, variacaoTotal,
            saldoBrl, resultado, explicacao, acerto, conferido);
    }

    private static decimal Arred(decimal v) => decimal.Round(v, 2, MidpointRounding.AwayFromZero);
}
