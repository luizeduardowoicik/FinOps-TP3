using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Data.Domain;

/// <summary>
/// Despesa em qualquer moeda. Guarda o valor original, a taxa e a data da taxa usadas,
/// a regra de câmbio aplicada e o valor convertido em BRL.
/// </summary>
public class Despesa : EntidadeBase
{
    public int PrestacaoContasId { get; private set; }
    public PrestacaoContas? PrestacaoContas { get; private set; }

    public int CategoriaDespesaId { get; private set; }
    public CategoriaDespesa? Categoria { get; private set; }

    public int CentroCustoId { get; private set; }
    public CentroCusto? CentroCusto { get; private set; }

    public int MoedaId { get; private set; }
    public Moeda? Moeda { get; private set; }

    [Required, StringLength(150, MinimumLength = 3)]
    public string Descricao { get; private set; } = string.Empty;

    public DateOnly DataDespesa { get; private set; }

    [Precision(18, 2), Range(0.01, 10_000_000)]
    public decimal ValorOriginal { get; private set; }

    /// <summary>Cotação usada (nula para BRL).</summary>
    public int? CotacaoCambioId { get; private set; }
    public CotacaoCambio? CotacaoCambio { get; private set; }

    [Precision(18, 6)]
    public decimal TaxaAplicada { get; private set; }

    /// <summary>Data do boletim PTAX efetivamente usado na conversão.</summary>
    public DateOnly DataTaxa { get; private set; }

    [Required, StringLength(400)]
    public string RegraCambio { get; private set; } = string.Empty;

    [Precision(18, 2)]
    public decimal ValorBrl { get; private set; }

    public bool ForaDaPolitica { get; private set; }

    public bool ExigeComprovante { get; private set; }

    [StringLength(300)]
    public string? Justificativa { get; private set; }

    /// <summary>1:1 — comprovante (nota fiscal ou recibo).</summary>
    public Comprovante? Comprovante { get; private set; }

    /// <summary>N:N com Tag.</summary>
    public ICollection<Tag> Tags { get; private set; } = new List<Tag>();

    private Despesa() { }

    public Despesa(CategoriaDespesa categoria, CentroCusto centroCusto, Moeda moeda, DateOnly dataDespesa,
        decimal valorOriginal, string descricao, CotacaoCambio? cotacao, decimal taxa, DateOnly dataTaxa,
        string regraCambio, PoliticaDespesa? politica, string? justificativa, DateOnly hoje)
    {
        if (!categoria.Ativa) throw new RegraNegocioException("CATEGORIA_INATIVA", $"A categoria {categoria.Nome} está inativa.");
        if (!centroCusto.Ativo) throw new RegraNegocioException("CENTRO_CUSTO_INATIVO", $"O centro de custo {centroCusto.Codigo} está inativo.");
        if (valorOriginal <= 0) throw new EntradaInvalidaException("O valor da despesa deve ser maior que zero.");
        if (string.IsNullOrWhiteSpace(descricao) || descricao.Trim().Length < 3)
            throw new EntradaInvalidaException("Descrição deve ter ao menos 3 caracteres.");
        if (dataDespesa > hoje)
            throw new RegraNegocioException("DESPESA_DATA_FUTURA", "A data da despesa não pode ser futura.");
        if (!moeda.EhReal && cotacao is null)
            throw new RegraNegocioException("COTACAO_OBRIGATORIA", "Despesa em moeda estrangeira exige cotação registrada (taxa e data).");
        if (moeda.EhReal && taxa != 1m)
            throw new RegraNegocioException("TAXA_INVALIDA", "Despesa em BRL deve usar taxa 1.");
        if (taxa <= 0) throw new EntradaInvalidaException("Taxa de câmbio inválida.");

        Categoria = categoria;
        CategoriaDespesaId = categoria.Id;
        CentroCusto = centroCusto;
        CentroCustoId = centroCusto.Id;
        Moeda = moeda;
        MoedaId = moeda.Id;
        DataDespesa = dataDespesa;
        ValorOriginal = decimal.Round(valorOriginal, 2, MidpointRounding.AwayFromZero);
        Descricao = descricao.Trim();
        CotacaoCambio = cotacao;
        CotacaoCambioId = cotacao?.Id;
        TaxaAplicada = taxa;
        DataTaxa = dataTaxa;
        RegraCambio = regraCambio;
        ValorBrl = decimal.Round(ValorOriginal * taxa, 2, MidpointRounding.AwayFromZero);
        Justificativa = string.IsNullOrWhiteSpace(justificativa) ? null : justificativa.Trim();

        if (politica is not null)
        {
            ForaDaPolitica = ValorBrl > politica.LimitePorItemBrl;
            ExigeComprovante = ValorBrl > politica.ComprovanteObrigatorioAcimaBrl;
            if (ForaDaPolitica && Justificativa is null)
                throw new RegraNegocioException("DESPESA_ACIMA_LIMITE",
                    $"R$ {ValorBrl:N2} excede o limite de R$ {politica.LimitePorItemBrl:N2} da categoria {categoria.Nome}. Informe uma justificativa.");
        }
    }

    public void RegistrarComprovante(Comprovante comprovante)
    {
        if (PrestacaoContas is { PodeEditar: false })
            throw new RegraNegocioException("PRESTACAO_BLOQUEADA", "A prestação não pode mais ser alterada.");
        if (Math.Abs(comprovante.ValorDocumento - ValorOriginal) > 0.01m)
            throw new RegraNegocioException("COMPROVANTE_DIVERGENTE",
                $"Valor do comprovante ({comprovante.ValorDocumento:N2}) difere do valor da despesa ({ValorOriginal:N2} {Moeda?.Codigo}).");
        if (comprovante.DataEmissao > DataDespesa.AddDays(5) || comprovante.DataEmissao < DataDespesa.AddDays(-30))
            throw new RegraNegocioException("COMPROVANTE_DATA_INVALIDA", "A data de emissão do comprovante não é compatível com a data da despesa.");
        Comprovante = comprovante;
    }

    public void DefinirTags(IEnumerable<Tag> tags)
    {
        Tags.Clear();
        foreach (var tag in tags) Tags.Add(tag);
    }
}
