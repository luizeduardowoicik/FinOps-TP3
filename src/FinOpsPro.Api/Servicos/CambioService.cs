using FinOpsPro.Api.Integracoes.Ptax;
using FinOpsPro.Data;
using FinOpsPro.Data.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FinOpsPro.Api.Servicos;

/// <summary>Resultado de uma consulta de câmbio, pronto para converter valores.</summary>
public sealed record ResultadoCotacao(
    Moeda Moeda,
    CotacaoCambio? Cotacao,
    decimal Taxa,
    DateOnly DataSolicitada,
    DateOnly DataTaxa,
    RegraCotacao Regra,
    string DescricaoRegra,
    string Fonte,
    bool VeioDoCache,
    DateTime? ConsultadoEmUtc);

/// <summary>
/// Regras de câmbio do FinOps Pro:
/// 1. A taxa usada é a PTAX de VENDA do boletim de FECHAMENTO do BCB.
/// 2. Data sem PTAX (sábado, domingo, feriado ou boletim ainda não publicado) →
///    usa o fechamento do dia útil imediatamente anterior, procurando até N dias para trás.
/// 3. Toda cotação usada é gravada (cache) com data pedida, data efetiva, origem e regra.
///    Consultas seguintes da mesma moeda/data reutilizam o registro, garantindo que todas
///    as conversões do mesmo dia usem a mesma taxa.
/// 4. BRL não consulta o BCB: taxa 1.
/// </summary>
public class CambioService(
    FinOpsDbContext db,
    PtaxClient ptax,
    CalendarioService calendario,
    IOptions<PtaxOptions> opcoes,
    ILogger<CambioService> logger)
{
    public async Task<ResultadoCotacao> ObterAsync(string? codigoMoeda, DateOnly data, CancellationToken ct)
    {
        var moeda = await ValidarMoedaAsync(codigoMoeda, ct);
        var hoje = calendario.Hoje();

        if (data > hoje)
            throw new RegraNegocioException("COTACAO_DATA_FUTURA", $"Não existe PTAX para data futura ({data:dd/MM/yyyy}).");
        if (data < new DateOnly(1985, 1, 1))
            throw new EntradaInvalidaException("Data anterior ao início da série PTAX disponível.");

        if (moeda.EhReal)
            return new ResultadoCotacao(moeda, null, 1m, data, data, RegraCotacao.MoedaNacional,
                "Moeda nacional (BRL): taxa 1, sem consulta à PTAX.", "Interna", false, null);

        // Cache local (cotação já usada para esta moeda/data, vinda do BCB ou manual)
        var cache = await db.Cotacoes.FirstOrDefaultAsync(c => c.MoedaId == moeda.Id && c.DataSolicitada == data, ct);
        if (cache is not null)
            return Montar(moeda, cache, veioDoCache: true);

        var janela = Math.Max(4, opcoes.Value.JanelaRetroativaDias);
        var inicio = data.AddDays(-janela);
        var boletins = await ptax.ObterCotacoesPeriodoAsync(moeda.Codigo, inicio, data, ct);

        var fechamento = boletins
            .Where(b => b.TipoBoletim is not null && b.TipoBoletim.StartsWith("Fechamento", StringComparison.OrdinalIgnoreCase))
            .Select(b => new { Boletim = b, DataHora = PtaxClient.ParseDataHora(b.DataHoraCotacao) })
            .Where(x => x.DataHora is not null && DateOnly.FromDateTime(x.DataHora.Value) <= data && x.Boletim.CotacaoVenda > 0)
            .OrderByDescending(x => x.DataHora)
            .FirstOrDefault();

        if (fechamento is null)
            throw new NaoEncontradoException(
                $"O Banco Central não publicou PTAX de fechamento para {moeda.Codigo} entre {inicio:dd/MM/yyyy} e {data:dd/MM/yyyy}.");

        var dataCotacao = DateOnly.FromDateTime(fechamento.DataHora!.Value);
        var venda = fechamento.Boletim.CotacaoVenda;
        RegraCotacao regra;
        string descricao;

        if (dataCotacao == data)
        {
            regra = RegraCotacao.MesmaData;
            descricao = $"PTAX de fechamento de {data:dd/MM/yyyy}, taxa de venda {venda:N4}.";
        }
        else
        {
            var motivo = await calendario.MotivoDiaNaoUtilAsync(data, ct)
                         ?? (data == hoje
                             ? "o dia corrente e a PTAX de fechamento ainda não foi publicada (sai por volta das 13h)"
                             : "um dia sem boletim PTAX publicado");
            regra = RegraCotacao.DiaUtilAnterior;
            descricao = $"{data:dd/MM/yyyy} é {motivo}; aplicada a PTAX de fechamento do dia útil anterior " +
                        $"({dataCotacao:dd/MM/yyyy}), taxa de venda {venda:N4}.";
        }

        var cotacao = CotacaoCambio.DaPtax(moeda, data, dataCotacao, fechamento.Boletim.CotacaoCompra, venda,
            fechamento.Boletim.TipoBoletim, fechamento.DataHora, regra, descricao);

        db.Cotacoes.Add(cotacao);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Outra requisição gravou a mesma moeda/data ao mesmo tempo: usa o registro existente.
            logger.LogInformation(ex, "Cotação {Moeda} {Data} já gravada por outra requisição", moeda.Codigo, data);
            db.Entry(cotacao).State = EntityState.Detached;
            var existente = await db.Cotacoes.FirstAsync(c => c.MoedaId == moeda.Id && c.DataSolicitada == data, ct);
            return Montar(moeda, existente, veioDoCache: true);
        }

        logger.LogInformation("PTAX {Moeda} para {Data}: {Taxa} ({Regra})", moeda.Codigo, data, venda, regra);
        return Montar(moeda, cotacao, veioDoCache: false);
    }

    /// <summary>Financeiro registra taxa manual (ex.: BCB fora do ar no dia da demonstração).</summary>
    public async Task<ResultadoCotacao> RegistrarManualAsync(string? codigoMoeda, DateOnly data, decimal compra, decimal venda,
        string justificativa, CancellationToken ct)
    {
        var moeda = await ValidarMoedaAsync(codigoMoeda, ct);
        if (moeda.EhReal) throw new RegraNegocioException("COTACAO_BRL", "BRL não precisa de cotação.");
        if (data > calendario.Hoje()) throw new RegraNegocioException("COTACAO_DATA_FUTURA", "Não é possível registrar cotação para data futura.");

        var existente = await db.Cotacoes.FirstOrDefaultAsync(c => c.MoedaId == moeda.Id && c.DataSolicitada == data, ct);
        if (existente is not null)
            throw new RegraNegocioException("COTACAO_JA_REGISTRADA",
                $"Já existe cotação de {moeda.Codigo} para {data:dd/MM/yyyy} (origem {existente.Origem}, taxa {existente.TaxaAplicada:N4}).");

        var cotacao = CotacaoCambio.Manual(moeda, data, compra, venda, justificativa);
        db.Cotacoes.Add(cotacao);
        await db.SaveChangesAsync(ct);
        return Montar(moeda, cotacao, veioDoCache: false);
    }

    private async Task<Moeda> ValidarMoedaAsync(string? codigoMoeda, CancellationToken ct)
    {
        var codigo = (codigoMoeda ?? string.Empty).Trim().ToUpperInvariant();
        if (codigo.Length != 3 || !codigo.All(c => c is >= 'A' and <= 'Z'))
            throw new EntradaInvalidaException("Código de moeda inválido. Use 3 letras do padrão ISO 4217 (ex.: USD).");

        var moeda = await db.Moedas.FirstOrDefaultAsync(m => m.Codigo == codigo, ct)
                    ?? throw new NaoEncontradoException($"A moeda {codigo} não está cadastrada no FinOps Pro.");
        if (!moeda.Ativa)
            throw new RegraNegocioException("MOEDA_INATIVA", $"A moeda {codigo} está inativa.");
        return moeda;
    }

    private static ResultadoCotacao Montar(Moeda moeda, CotacaoCambio c, bool veioDoCache)
    {
        var fonte = c.Origem == OrigemCotacao.BcbPtax ? "Banco Central do Brasil — PTAX" : "Manual (financeiro)";
        if (veioDoCache) fonte += " · cache local";
        return new ResultadoCotacao(moeda, c, c.TaxaAplicada, c.DataSolicitada, c.DataCotacao, c.Regra, c.DescricaoRegra,
            fonte, veioDoCache, c.ConsultadoEm);
    }
}
