using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Data.Domain;

/// <summary>Categoria de despesa (hospedagem, alimentação...). Recurso com CRUD completo.</summary>
public class CategoriaDespesa : EntidadeBase
{
    [Required, StringLength(60, MinimumLength = 3)]
    public string Nome { get; private set; } = string.Empty;

    [StringLength(200)]
    public string? Descricao { get; private set; }

    public bool Ativa { get; private set; } = true;

    /// <summary>1:N — histórico de políticas com vigência.</summary>
    public ICollection<PoliticaDespesa> Politicas { get; private set; } = new List<PoliticaDespesa>();

    public ICollection<Despesa> Despesas { get; private set; } = new List<Despesa>();

    private CategoriaDespesa() { }

    public CategoriaDespesa(string nome, string? descricao)
    {
        Atualizar(nome, descricao, true);
    }

    public void Atualizar(string nome, string? descricao, bool ativa)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.Trim().Length < 3)
            throw new EntradaInvalidaException("Nome da categoria deve ter ao menos 3 caracteres.");
        Nome = nome.Trim();
        Descricao = string.IsNullOrWhiteSpace(descricao) ? null : descricao.Trim();
        Ativa = ativa;
    }

    /// <summary>Cria (ou ajusta, se já existir na mesma data) a política vigente a partir de <paramref name="vigenteDesde"/>.</summary>
    public PoliticaDespesa DefinirPolitica(decimal limitePorItemBrl, decimal comprovanteObrigatorioAcimaBrl, DateOnly vigenteDesde)
    {
        var existente = Politicas.FirstOrDefault(p => p.VigenteDesde == vigenteDesde);
        if (existente is not null)
        {
            existente.Alterar(limitePorItemBrl, comprovanteObrigatorioAcimaBrl);
            return existente;
        }

        var politica = new PoliticaDespesa(this, limitePorItemBrl, comprovanteObrigatorioAcimaBrl, vigenteDesde);
        Politicas.Add(politica);
        return politica;
    }

    /// <summary>Política vigente na data; se a data for anterior a todas, usa a mais antiga.</summary>
    public PoliticaDespesa? PoliticaVigenteEm(DateOnly data) =>
        Politicas.Where(p => p.VigenteDesde <= data).OrderByDescending(p => p.VigenteDesde).FirstOrDefault()
        ?? Politicas.OrderBy(p => p.VigenteDesde).FirstOrDefault();
}

/// <summary>Limites da categoria (em BRL) a partir de uma data de vigência.</summary>
public class PoliticaDespesa : EntidadeBase
{
    public int CategoriaDespesaId { get; private set; }
    public CategoriaDespesa? Categoria { get; private set; }

    /// <summary>Acima deste valor a despesa fica "fora da política" e exige justificativa.</summary>
    [Precision(18, 2), Range(0.01, 1_000_000)]
    public decimal LimitePorItemBrl { get; private set; }

    /// <summary>Acima deste valor o comprovante é obrigatório para enviar a prestação.</summary>
    [Precision(18, 2), Range(0, 1_000_000)]
    public decimal ComprovanteObrigatorioAcimaBrl { get; private set; }

    public DateOnly VigenteDesde { get; private set; }

    private PoliticaDespesa() { }

    internal PoliticaDespesa(CategoriaDespesa categoria, decimal limite, decimal comprovanteAcima, DateOnly vigenteDesde)
    {
        Categoria = categoria;
        CategoriaDespesaId = categoria.Id;
        VigenteDesde = vigenteDesde;
        Alterar(limite, comprovanteAcima);
    }

    internal void Alterar(decimal limite, decimal comprovanteAcima)
    {
        if (limite <= 0) throw new EntradaInvalidaException("Limite por item deve ser maior que zero.");
        if (comprovanteAcima < 0) throw new EntradaInvalidaException("Valor de exigência de comprovante não pode ser negativo.");
        LimitePorItemBrl = limite;
        ComprovanteObrigatorioAcimaBrl = comprovanteAcima;
    }
}

/// <summary>Marcador livre de despesas. N:N com Despesa (tabela de junção implícita DespesaTag).</summary>
public class Tag : EntidadeBase
{
    [Required, StringLength(40)]
    public string Nome { get; private set; } = string.Empty;

    public ICollection<Despesa> Despesas { get; private set; } = new List<Despesa>();

    private Tag() { }

    public Tag(string nome) => Nome = nome.Trim();
}
