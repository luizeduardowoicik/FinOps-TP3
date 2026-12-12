using System.Text.Json.Serialization;

namespace FinOpsPro.Api.Integracoes.Ptax;

/// <summary>Envelope OData devolvido pela API Olinda do BCB: { "value": [ ... ] }.</summary>
public sealed class PtaxRespostaDto<T>
{
    [JsonPropertyName("value")]
    public List<T>? Value { get; set; }
}

/// <summary>Item de CotacaoMoedaPeriodo (boletins de abertura, intermediários e fechamento).</summary>
public sealed class PtaxCotacaoDto
{
    [JsonPropertyName("paridadeCompra")]
    public decimal ParidadeCompra { get; set; }

    [JsonPropertyName("paridadeVenda")]
    public decimal ParidadeVenda { get; set; }

    [JsonPropertyName("cotacaoCompra")]
    public decimal CotacaoCompra { get; set; }

    [JsonPropertyName("cotacaoVenda")]
    public decimal CotacaoVenda { get; set; }

    /// <summary>Formato do BCB: "2026-11-13 13:04:28.630".</summary>
    [JsonPropertyName("dataHoraCotacao")]
    public string? DataHoraCotacao { get; set; }

    /// <summary>"Abertura", "Intermediário" ou "Fechamento PTAX" / "Fechamento".</summary>
    [JsonPropertyName("tipoBoletim")]
    public string? TipoBoletim { get; set; }
}

/// <summary>Item do recurso Moedas.</summary>
public sealed class PtaxMoedaDto
{
    [JsonPropertyName("simbolo")]
    public string? Simbolo { get; set; }

    [JsonPropertyName("nomeFormatado")]
    public string? NomeFormatado { get; set; }

    [JsonPropertyName("tipoMoeda")]
    public string? TipoMoeda { get; set; }
}

public sealed class PtaxOptions
{
    public const string Secao = "Ptax";

    public string BaseUrl { get; set; } = "https://olinda.bcb.gov.br/olinda/servico/PTAX/versao/v1/odata/";

    public int TimeoutSegundos { get; set; } = 10;

    /// <summary>Quantos dias para trás procurar o último boletim (cobre feriados prolongados).</summary>
    public int JanelaRetroativaDias { get; set; } = 10;
}
