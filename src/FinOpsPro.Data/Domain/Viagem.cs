using System.ComponentModel.DataAnnotations;

namespace FinOpsPro.Data.Domain;

/// <summary>Viagem/missão que agrupa adiantamentos e prestações de contas.</summary>
public class Viagem : EntidadeBase
{
    public int SolicitanteId { get; private set; }
    public Usuario? Solicitante { get; private set; }

    [Required, StringLength(120, MinimumLength = 3)]
    public string Titulo { get; private set; } = string.Empty;

    [Required, StringLength(100)]
    public string Destino { get; private set; } = string.Empty;

    /// <summary>País (ISO 3166-1 alfa-2).</summary>
    [Required, StringLength(2, MinimumLength = 2), RegularExpression("^[A-Z]{2}$")]
    public string Pais { get; private set; } = string.Empty;

    public DateOnly DataInicio { get; private set; }
    public DateOnly DataFim { get; private set; }

    [StringLength(300)]
    public string? Finalidade { get; private set; }

    public ICollection<Adiantamento> Adiantamentos { get; private set; } = new List<Adiantamento>();
    public ICollection<PrestacaoContas> Prestacoes { get; private set; } = new List<PrestacaoContas>();

    private Viagem() { }

    public Viagem(Usuario solicitante, string titulo, string destino, string pais,
        DateOnly inicio, DateOnly fim, string? finalidade)
    {
        if (fim < inicio) throw new RegraNegocioException("VIAGEM_PERIODO_INVALIDO", "A data final da viagem é anterior à inicial.");
        if (string.IsNullOrWhiteSpace(titulo)) throw new EntradaInvalidaException("Título da viagem é obrigatório.");
        Solicitante = solicitante;
        SolicitanteId = solicitante.Id;
        Titulo = titulo.Trim();
        Destino = destino.Trim();
        Pais = pais.Trim().ToUpperInvariant();
        DataInicio = inicio;
        DataFim = fim;
        Finalidade = finalidade;
    }

    /// <summary>A data está no período da viagem, com tolerância de dias antes/depois (deslocamento).</summary>
    public bool Contem(DateOnly data, int toleranciaDias = 1) =>
        data >= DataInicio.AddDays(-toleranciaDias) && data <= DataFim.AddDays(toleranciaDias);
}
