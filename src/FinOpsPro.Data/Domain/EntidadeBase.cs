using System.ComponentModel.DataAnnotations;

namespace FinOpsPro.Data.Domain;

/// <summary>Base comum: chave inteira e data de criação (UTC).</summary>
public abstract class EntidadeBase
{
    [Key]
    public int Id { get; protected set; }

    public DateTime CriadoEm { get; protected set; } = DateTime.UtcNow;
}
