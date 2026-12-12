using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Data.Domain;

/// <summary>Moeda aceita em despesas e adiantamentos (código ISO 4217).</summary>
public class Moeda : EntidadeBase
{
    public const string Real = "BRL";

    [Required, StringLength(3, MinimumLength = 3), RegularExpression("^[A-Z]{3}$")]
    public string Codigo { get; private set; } = string.Empty;

    [Required, StringLength(60)]
    public string Nome { get; private set; } = string.Empty;

    [Required, StringLength(5)]
    public string Simbolo { get; private set; } = string.Empty;

    public bool Ativa { get; private set; } = true;

    public ICollection<CotacaoCambio> Cotacoes { get; private set; } = new List<CotacaoCambio>();

    public bool EhReal => Codigo == Real;

    private Moeda() { }

    public Moeda(string codigo, string nome, string simbolo)
    {
        Codigo = codigo.ToUpperInvariant();
        Nome = nome;
        Simbolo = simbolo;
    }
}

/// <summary>
/// Cotação usada numa conversão. Guarda a data pedida, a data efetiva da PTAX,
/// a origem do dado e a regra aplicada (ex.: fim de semana → dia útil anterior).
/// Também serve de cache: uma linha por moeda + data solicitada.
/// </summary>
public class CotacaoCambio : EntidadeBase
{
    public int MoedaId { get; private set; }
    public Moeda? Moeda { get; private set; }

    /// <summary>Data para a qual a cotação foi pedida (ex.: data da despesa).</summary>
    public DateOnly DataSolicitada { get; private set; }

    /// <summary>Data do boletim PTAX efetivamente usado.</summary>
    public DateOnly DataCotacao { get; private set; }

    [Precision(18, 6)]
    public decimal CotacaoCompra { get; private set; }

    [Precision(18, 6)]
    public decimal CotacaoVenda { get; private set; }

    [StringLength(40)]
    public string? TipoBoletim { get; private set; }

    public DateTime? DataHoraBoletim { get; private set; }

    public OrigemCotacao Origem { get; private set; }

    public RegraCotacao Regra { get; private set; }

    [Required, StringLength(400)]
    public string DescricaoRegra { get; private set; } = string.Empty;

    /// <summary>Quando o sistema consultou/registrou o dado (UTC).</summary>
    public DateTime ConsultadoEm { get; private set; } = DateTime.UtcNow;

    /// <summary>Taxa usada nas conversões: PTAX de venda.</summary>
    public decimal TaxaAplicada => CotacaoVenda;

    private CotacaoCambio() { }

    public static CotacaoCambio DaPtax(Moeda moeda, DateOnly dataSolicitada, DateOnly dataCotacao,
        decimal compra, decimal venda, string? tipoBoletim, DateTime? dataHoraBoletim,
        RegraCotacao regra, string descricaoRegra)
    {
        Validar(compra, venda, dataSolicitada, dataCotacao);
        return new CotacaoCambio
        {
            Moeda = moeda,
            MoedaId = moeda.Id,
            DataSolicitada = dataSolicitada,
            DataCotacao = dataCotacao,
            CotacaoCompra = compra,
            CotacaoVenda = venda,
            TipoBoletim = tipoBoletim,
            DataHoraBoletim = dataHoraBoletim,
            Origem = OrigemCotacao.BcbPtax,
            Regra = regra,
            DescricaoRegra = descricaoRegra
        };
    }

    public static CotacaoCambio Manual(Moeda moeda, DateOnly data, decimal compra, decimal venda, string justificativa)
    {
        if (string.IsNullOrWhiteSpace(justificativa))
            throw new RegraNegocioException("COTACAO_MANUAL_SEM_JUSTIFICATIVA", "Informe a justificativa da cotação manual.");
        Validar(compra, venda, data, data);
        return new CotacaoCambio
        {
            Moeda = moeda,
            MoedaId = moeda.Id,
            DataSolicitada = data,
            DataCotacao = data,
            CotacaoCompra = compra,
            CotacaoVenda = venda,
            TipoBoletim = "Manual",
            Origem = OrigemCotacao.Manual,
            Regra = RegraCotacao.Manual,
            DescricaoRegra = $"Cotação manual informada pelo financeiro: {justificativa.Trim()}"
        };
    }

    private static void Validar(decimal compra, decimal venda, DateOnly solicitada, DateOnly cotacao)
    {
        if (compra <= 0 || venda <= 0) throw new EntradaInvalidaException("Cotação deve ser maior que zero.");
        if (cotacao > solicitada) throw new EntradaInvalidaException("A data da cotação não pode ser posterior à data solicitada.");
    }
}

/// <summary>Feriado que afeta o calendário bancário (sem PTAX e sem contagem de dia útil).</summary>
public class Feriado : EntidadeBase
{
    public DateOnly Data { get; private set; }

    [Required, StringLength(80)]
    public string Nome { get; private set; } = string.Empty;

    [Required, StringLength(20)]
    public string Abrangencia { get; private set; } = "Nacional";

    private Feriado() { }

    public Feriado(DateOnly data, string nome, string abrangencia = "Nacional")
    {
        Data = data;
        Nome = nome;
        Abrangencia = abrangencia;
    }
}
