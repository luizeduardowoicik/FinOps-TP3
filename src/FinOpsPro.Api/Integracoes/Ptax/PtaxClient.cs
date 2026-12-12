using System.Globalization;
using System.Net;
using System.Text.Json;
using FinOpsPro.Data.Domain;

namespace FinOpsPro.Api.Integracoes.Ptax;

/// <summary>
/// Cliente tipado da API PTAX do Banco Central (Olinda/OData). Gratuita e sem chave.
/// Documentação: https://dadosabertos.bcb.gov.br/dataset/taxas-de-cambio-todos-os-boletins-diarios
/// Registrado com AddHttpClient&lt;PtaxClient&gt; no Program.cs.
/// </summary>
public class PtaxClient(HttpClient http, ILogger<PtaxClient> logger)
{
    public const string NomeServico = "PTAX/BCB";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Todos os boletins da moeda no período [inicio, fim].</summary>
    public async Task<IReadOnlyList<PtaxCotacaoDto>> ObterCotacoesPeriodoAsync(
        string moeda, DateOnly inicio, DateOnly fim, CancellationToken ct)
    {
        // A API espera datas no formato MM-dd-yyyy entre aspas simples.
        var url = "CotacaoMoedaPeriodo(moeda=@moeda,dataInicial=@dataInicial,dataFinalCotacao=@dataFinalCotacao)" +
                  $"?@moeda={Q(moeda)}&@dataInicial={Q(inicio.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture))}" +
                  $"&@dataFinalCotacao={Q(fim.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture))}" +
                  "&$format=json&$select=paridadeCompra,paridadeVenda,cotacaoCompra,cotacaoVenda,dataHoraCotacao,tipoBoletim";

        var resposta = await GetAsync<PtaxCotacaoDto>(url, ct);
        return resposta;
    }

    /// <summary>Moedas disponíveis no BCB.</summary>
    public Task<IReadOnlyList<PtaxMoedaDto>> ObterMoedasAsync(CancellationToken ct) =>
        GetAsync<PtaxMoedaDto>("Moedas?$format=json&$select=simbolo,nomeFormatado,tipoMoeda", ct);

    private async Task<IReadOnlyList<T>> GetAsync<T>(string url, CancellationToken ct)
    {
        HttpResponseMessage resposta;
        try
        {
            resposta = await http.GetAsync(url, ct);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Timeout ao consultar {Servico}", NomeServico);
            throw new ServicoExternoIndisponivelException(NomeServico, "O Banco Central não respondeu a tempo (timeout). Tente novamente em instantes.", ex);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Falha de rede ao consultar {Servico}", NomeServico);
            throw new ServicoExternoIndisponivelException(NomeServico, "Não foi possível conectar ao serviço PTAX do Banco Central.", ex);
        }

        using (resposta)
        {
            if (resposta.StatusCode == HttpStatusCode.BadRequest)
                throw new EntradaInvalidaException("O Banco Central recusou os parâmetros da consulta (moeda ou data inválida).");

            if (!resposta.IsSuccessStatusCode)
            {
                logger.LogWarning("{Servico} respondeu {Status}", NomeServico, (int)resposta.StatusCode);
                throw new ServicoExternoIndisponivelException(NomeServico,
                    $"O serviço PTAX do Banco Central está indisponível (HTTP {(int)resposta.StatusCode}).");
            }

            try
            {
                await using var corpo = await resposta.Content.ReadAsStreamAsync(ct);
                var dto = await JsonSerializer.DeserializeAsync<PtaxRespostaDto<T>>(corpo, Json, ct);
                return dto?.Value ?? [];
            }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "Resposta inválida de {Servico}", NomeServico);
                throw new ServicoExternoIndisponivelException(NomeServico, "O Banco Central devolveu uma resposta em formato inesperado.", ex);
            }
        }
    }

    private static string Q(string valor) => Uri.EscapeDataString($"'{valor}'");

    /// <summary>Converte "2026-11-13 13:04:28.630" em DateTime.</summary>
    public static DateTime? ParseDataHora(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        string[] formatos = ["yyyy-MM-dd HH:mm:ss.fff", "yyyy-MM-dd HH:mm:ss.ff", "yyyy-MM-dd HH:mm:ss.f", "yyyy-MM-dd HH:mm:ss"];
        return DateTime.TryParseExact(valor.Trim(), formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
            ? dt
            : DateTime.TryParse(valor, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) ? dt : null;
    }
}
