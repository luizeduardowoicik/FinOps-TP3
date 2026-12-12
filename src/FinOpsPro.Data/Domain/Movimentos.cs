using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Data.Domain;

/// <summary>Registro de cada decisão de aprovação (trilha de auditoria das alçadas).</summary>
public class Aprovacao : EntidadeBase
{
    public TipoDocumentoAprovacao TipoDocumento { get; private set; }

    public int? AdiantamentoId { get; private set; }
    public Adiantamento? Adiantamento { get; private set; }

    public int? PrestacaoContasId { get; private set; }
    public PrestacaoContas? PrestacaoContas { get; private set; }

    public int AprovadorId { get; private set; }
    public Usuario? Aprovador { get; private set; }

    public DecisaoAprovacao Decisao { get; private set; }

    [StringLength(300)]
    public string? Comentario { get; private set; }

    public DateTime DecididoEm { get; private set; } = DateTime.UtcNow;

    private Aprovacao() { }

    internal static Aprovacao ParaAdiantamento(Adiantamento a, Usuario aprovador, DecisaoAprovacao decisao, string? comentario) => new()
    {
        TipoDocumento = TipoDocumentoAprovacao.Adiantamento,
        Adiantamento = a,
        Aprovador = aprovador,
        AprovadorId = aprovador.Id,
        Decisao = decisao,
        Comentario = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim()
    };

    internal static Aprovacao ParaPrestacao(PrestacaoContas p, Usuario aprovador, DecisaoAprovacao decisao, string? comentario) => new()
    {
        TipoDocumento = TipoDocumentoAprovacao.PrestacaoContas,
        PrestacaoContas = p,
        Aprovador = aprovador,
        AprovadorId = aprovador.Id,
        Decisao = decisao,
        Comentario = string.IsNullOrWhiteSpace(comentario) ? null : comentario.Trim()
    };
}

/// <summary>
/// Movimento financeiro com vencimento: saída do adiantamento, reembolso ao colaborador
/// ou devolução do colaborador à empresa.
/// </summary>
public class Pagamento : EntidadeBase
{
    public TipoPagamento Tipo { get; private set; }

    public StatusPagamento Status { get; private set; } = StatusPagamento.Pendente;

    public int? AdiantamentoId { get; private set; }
    public Adiantamento? Adiantamento { get; private set; }

    public int? PrestacaoContasId { get; private set; }
    public PrestacaoContas? PrestacaoContas { get; private set; }

    /// <summary>Colaborador envolvido (recebe no reembolso, paga na devolução).</summary>
    public int ColaboradorId { get; private set; }
    public Usuario? Colaborador { get; private set; }

    [Precision(18, 2), Range(0.01, 10_000_000)]
    public decimal ValorBrl { get; private set; }

    public DateOnly DataVencimento { get; private set; }

    public DateOnly? DataLiquidacao { get; private set; }

    [Required, StringLength(200)]
    public string Descricao { get; private set; } = string.Empty;

    private Pagamento() { }

    internal static Pagamento DeAdiantamento(Adiantamento a, decimal valorBrl, DateOnly dataPagamento) => new()
    {
        Tipo = TipoPagamento.Adiantamento,
        Adiantamento = a,
        ColaboradorId = a.SolicitanteId,
        ValorBrl = valorBrl,
        DataVencimento = dataPagamento,
        DataLiquidacao = dataPagamento,
        Status = StatusPagamento.Liquidado,
        Descricao = $"Adiantamento {a.Codigo} ({a.ValorSolicitado:N2} {a.Moeda?.Codigo})"
    };

    internal static Pagamento DeAcerto(PrestacaoContas p, TipoPagamento tipo, decimal valorBrl, DateOnly vencimento) => new()
    {
        Tipo = tipo,
        PrestacaoContas = p,
        ColaboradorId = p.SolicitanteId,
        ValorBrl = valorBrl,
        DataVencimento = vencimento,
        Descricao = tipo == TipoPagamento.Reembolso
            ? $"Reembolso ao colaborador — prestação {p.Codigo}"
            : $"Devolução do colaborador — prestação {p.Codigo}"
    };

    public void Liquidar(DateOnly data, DateOnly hoje)
    {
        if (Status == StatusPagamento.Liquidado)
            throw new RegraNegocioException("PAGAMENTO_JA_LIQUIDADO", "Este pagamento já foi liquidado.");
        if (data > hoje) throw new RegraNegocioException("LIQUIDACAO_DATA_FUTURA", "A data de liquidação não pode ser futura.");
        Status = StatusPagamento.Liquidado;
        DataLiquidacao = data;
    }

    public bool EstaVencido(DateOnly hoje) => Status == StatusPagamento.Pendente && DataVencimento < hoje;
}

/// <summary>Histórico de mudanças de status (quem, quando, de/para).</summary>
public class HistoricoStatus : EntidadeBase
{
    [Required, StringLength(40)]
    public string Entidade { get; private set; } = string.Empty;

    public int EntidadeId { get; private set; }

    [StringLength(30)]
    public string? StatusAnterior { get; private set; }

    [Required, StringLength(30)]
    public string StatusNovo { get; private set; } = string.Empty;

    public int UsuarioId { get; private set; }
    public Usuario? Usuario { get; private set; }

    [StringLength(300)]
    public string? Observacao { get; private set; }

    private HistoricoStatus() { }

    public HistoricoStatus(string entidade, int entidadeId, string? anterior, string novo, int usuarioId, string? observacao)
    {
        Entidade = entidade;
        EntidadeId = entidadeId;
        StatusAnterior = anterior;
        StatusNovo = novo;
        UsuarioId = usuarioId;
        Observacao = observacao;
    }
}
