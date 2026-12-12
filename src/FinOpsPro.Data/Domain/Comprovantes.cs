using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Data.Domain;

/// <summary>
/// Comprovante de despesa (abstrato). Herança TPH: NotaFiscal (documento brasileiro)
/// e Recibo (recibo/invoice, inclusive emitido no exterior) têm campos próprios.
/// </summary>
public abstract class Comprovante : EntidadeBase
{
    public int DespesaId { get; protected set; }
    public Despesa? Despesa { get; protected set; }

    [Required, StringLength(60)]
    public string NumeroDocumento { get; protected set; } = string.Empty;

    public DateOnly DataEmissao { get; protected set; }

    /// <summary>Valor no documento, na moeda da despesa.</summary>
    [Precision(18, 2), Range(0.01, 10_000_000)]
    public decimal ValorDocumento { get; protected set; }

    public abstract string TipoComprovante { get; }

    protected Comprovante() { }

    protected Comprovante(string numero, DateOnly emissao, decimal valor)
    {
        if (string.IsNullOrWhiteSpace(numero)) throw new EntradaInvalidaException("Número do documento é obrigatório.");
        if (valor <= 0) throw new EntradaInvalidaException("Valor do comprovante deve ser maior que zero.");
        NumeroDocumento = numero.Trim();
        DataEmissao = emissao;
        ValorDocumento = valor;
    }
}

/// <summary>Nota fiscal eletrônica brasileira (chave de 44 dígitos e CNPJ do emitente).</summary>
public class NotaFiscal : Comprovante
{
    [Required, StringLength(44, MinimumLength = 44), RegularExpression(@"^\d{44}$", ErrorMessage = "Chave de acesso deve ter 44 dígitos.")]
    public string ChaveAcesso { get; private set; } = string.Empty;

    [Required, StringLength(14, MinimumLength = 14), RegularExpression(@"^\d{14}$", ErrorMessage = "CNPJ deve ter 14 dígitos.")]
    public string CnpjEmitente { get; private set; } = string.Empty;

    [Required, StringLength(120)]
    public string RazaoSocialEmitente { get; private set; } = string.Empty;

    public override string TipoComprovante => "NotaFiscal";

    private NotaFiscal() { }

    public NotaFiscal(string numero, DateOnly emissao, decimal valor, string chaveAcesso, string cnpj, string razaoSocial)
        : base(numero, emissao, valor)
    {
        var chave = new string((chaveAcesso ?? "").Where(char.IsDigit).ToArray());
        var doc = new string((cnpj ?? "").Where(char.IsDigit).ToArray());
        if (chave.Length != 44) throw new EntradaInvalidaException("Chave de acesso da NF deve ter 44 dígitos.");
        if (doc.Length != 14) throw new EntradaInvalidaException("CNPJ do emitente deve ter 14 dígitos.");
        if (string.IsNullOrWhiteSpace(razaoSocial)) throw new EntradaInvalidaException("Razão social do emitente é obrigatória.");
        ChaveAcesso = chave;
        CnpjEmitente = doc;
        RazaoSocialEmitente = razaoSocial.Trim();
    }
}

/// <summary>Recibo ou invoice (comum em despesas no exterior).</summary>
public class Recibo : Comprovante
{
    [Required, StringLength(120)]
    public string NomePrestador { get; private set; } = string.Empty;

    /// <summary>Documento do prestador (CPF, tax id, VAT...).</summary>
    [StringLength(40)]
    public string? DocumentoPrestador { get; private set; }

    /// <summary>País de emissão (ISO alfa-2).</summary>
    [Required, StringLength(2, MinimumLength = 2), RegularExpression("^[A-Z]{2}$")]
    public string PaisEmissao { get; private set; } = "BR";

    public override string TipoComprovante => "Recibo";

    private Recibo() { }

    public Recibo(string numero, DateOnly emissao, decimal valor, string nomePrestador, string? documento, string paisEmissao)
        : base(numero, emissao, valor)
    {
        if (string.IsNullOrWhiteSpace(nomePrestador)) throw new EntradaInvalidaException("Nome do prestador é obrigatório.");
        var pais = (paisEmissao ?? "").Trim().ToUpperInvariant();
        if (pais.Length != 2 || !pais.All(char.IsLetter)) throw new EntradaInvalidaException("País de emissão deve ter 2 letras (ex.: US).");
        NomePrestador = nomePrestador.Trim();
        DocumentoPrestador = string.IsNullOrWhiteSpace(documento) ? null : documento.Trim();
        PaisEmissao = pais;
    }
}
