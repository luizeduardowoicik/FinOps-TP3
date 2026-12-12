using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Data.Domain;

/// <summary>
/// Prestação de contas: agrupa despesas e reconcilia com o adiantamento (se houver).
/// Fluxo: Rascunho → Enviada (solicitante) → Aprovada/Rejeitada (aprovador) → Finalizada (financeiro).
/// Uma prestação rejeitada volta a ser editável e pode ser reenviada.
/// </summary>
public class PrestacaoContas : EntidadeBase
{
    [Required, StringLength(20)]
    public string Codigo { get; private set; } = string.Empty;

    [Required, StringLength(120, MinimumLength = 3)]
    public string Titulo { get; private set; } = string.Empty;

    public int SolicitanteId { get; private set; }
    public Usuario? Solicitante { get; private set; }

    /// <summary>1:1 opcional com Adiantamento (FK única).</summary>
    public int? AdiantamentoId { get; private set; }
    public Adiantamento? Adiantamento { get; private set; }

    public int? ViagemId { get; private set; }
    public Viagem? Viagem { get; private set; }

    public StatusPrestacao Status { get; private set; } = StatusPrestacao.Rascunho;

    public DateTime? EnviadaEm { get; private set; }
    public DateTime? DecididaEm { get; private set; }
    public DateTime? FinalizadaEm { get; private set; }

    [Precision(18, 2)]
    public decimal TotalDespesasBrl { get; private set; }

    [Precision(18, 2)]
    public decimal ValorAdiantadoBrl { get; private set; }

    /// <summary>Adiantado − despesas. Positivo: colaborador devolve. Negativo: empresa reembolsa.</summary>
    [Precision(18, 2)]
    public decimal SaldoBrl { get; private set; }

    [Timestamp]
    public byte[]? RowVersion { get; private set; }

    public ICollection<Despesa> Despesas { get; private set; } = new List<Despesa>();
    public ICollection<Aprovacao> Aprovacoes { get; private set; } = new List<Aprovacao>();
    public ICollection<Pagamento> Pagamentos { get; private set; } = new List<Pagamento>();

    public bool PodeEditar => Status is StatusPrestacao.Rascunho or StatusPrestacao.Rejeitada;

    private PrestacaoContas() { }

    public PrestacaoContas(string codigo, string titulo, Usuario solicitante, Adiantamento? adiantamento, Viagem? viagem)
    {
        if (string.IsNullOrWhiteSpace(titulo) || titulo.Trim().Length < 3)
            throw new EntradaInvalidaException("Título deve ter ao menos 3 caracteres.");

        if (adiantamento is not null)
        {
            if (adiantamento.SolicitanteId != solicitante.Id)
                throw new AcessoNegadoException("O adiantamento pertence a outro colaborador.");
            if (adiantamento.Status != StatusAdiantamento.Pago)
                throw new RegraNegocioException("ADIANTAMENTO_NAO_PAGO",
                    $"Só é possível prestar contas de adiantamento pago (status atual: {adiantamento.Status}).");
            viagem ??= adiantamento.Viagem;
        }
        if (viagem is not null && viagem.SolicitanteId != solicitante.Id)
            throw new AcessoNegadoException("A viagem informada pertence a outro colaborador.");

        Codigo = codigo;
        Titulo = titulo.Trim();
        Solicitante = solicitante;
        SolicitanteId = solicitante.Id;
        Adiantamento = adiantamento;
        AdiantamentoId = adiantamento?.Id;
        Viagem = viagem;
        ViagemId = viagem?.Id;
        Recalcular();
    }

    public void AdicionarDespesa(Despesa despesa)
    {
        GarantirEditavel();
        if (Viagem is not null && !Viagem.Contem(despesa.DataDespesa))
            throw new RegraNegocioException("DESPESA_FORA_DA_VIAGEM",
                $"A data {despesa.DataDespesa:dd/MM/yyyy} está fora do período da viagem " +
                $"({Viagem.DataInicio:dd/MM/yyyy} a {Viagem.DataFim:dd/MM/yyyy}, tolerância de 1 dia).");
        Despesas.Add(despesa);
        Recalcular();
    }

    public void RemoverDespesa(Despesa despesa)
    {
        GarantirEditavel();
        Despesas.Remove(despesa);
        Recalcular();
    }

    public void Enviar(Usuario quem, DateTime agoraUtc)
    {
        if (quem.Id != SolicitanteId) throw new AcessoNegadoException("Somente o solicitante pode enviar a prestação.");
        GarantirEditavel();
        if (Despesas.Count == 0)
            throw new RegraNegocioException("PRESTACAO_VAZIA", "Inclua ao menos uma despesa antes de enviar.");

        var semComprovante = Despesas.Where(d => d.ExigeComprovante && d.Comprovante is null).ToList();
        if (semComprovante.Count > 0)
            throw new RegraNegocioException("COMPROVANTE_OBRIGATORIO",
                "Comprovante obrigatório (acima do limite da política) nas despesas: " +
                string.Join(", ", semComprovante.Select(d => d.Descricao)) + ".");

        if (Despesas.Any(d => d.ForaDaPolitica && string.IsNullOrWhiteSpace(d.Justificativa)))
            throw new RegraNegocioException("DESPESA_ACIMA_LIMITE", "Há despesa acima do limite sem justificativa.");

        Recalcular();
        Status = StatusPrestacao.Enviada;
        EnviadaEm = agoraUtc;
    }

    public void Aprovar(Usuario aprovador, string? comentario, DateTime agoraUtc)
    {
        GarantirStatus(StatusPrestacao.Enviada, "aprovar");
        GarantirSegregacao(aprovador, "aprovar");
        Status = StatusPrestacao.Aprovada;
        DecididaEm = agoraUtc;
        Aprovacoes.Add(Aprovacao.ParaPrestacao(this, aprovador, DecisaoAprovacao.Aprovado, comentario));
    }

    public void Rejeitar(Usuario aprovador, string comentario, DateTime agoraUtc)
    {
        GarantirStatus(StatusPrestacao.Enviada, "rejeitar");
        GarantirSegregacao(aprovador, "rejeitar");
        if (string.IsNullOrWhiteSpace(comentario))
            throw new RegraNegocioException("REJEICAO_SEM_MOTIVO", "Informe o motivo da rejeição.");
        Status = StatusPrestacao.Rejeitada;
        DecididaEm = agoraUtc;
        Aprovacoes.Add(Aprovacao.ParaPrestacao(this, aprovador, DecisaoAprovacao.Rejeitado, comentario));
    }

    /// <summary>
    /// Financeiro fecha a prestação: calcula o saldo, baixa o adiantamento e gera o
    /// pagamento de acerto (reembolso ou devolução) com vencimento em dias úteis.
    /// </summary>
    public Pagamento? Finalizar(Usuario financeiro, DateOnly vencimentoAcerto, DateTime agoraUtc)
    {
        GarantirStatus(StatusPrestacao.Aprovada, "finalizar");
        GarantirSegregacao(financeiro, "finalizar");

        Recalcular();
        Adiantamento?.MarcarPrestado();
        Status = StatusPrestacao.Finalizada;
        FinalizadaEm = agoraUtc;

        if (SaldoBrl == 0) return null;

        var pagamento = SaldoBrl < 0
            ? Pagamento.DeAcerto(this, TipoPagamento.Reembolso, -SaldoBrl, vencimentoAcerto)
            : Pagamento.DeAcerto(this, TipoPagamento.Devolucao, SaldoBrl, vencimentoAcerto);
        Pagamentos.Add(pagamento);
        return pagamento;
    }

    public void Recalcular()
    {
        TotalDespesasBrl = Despesas.Sum(d => d.ValorBrl);
        ValorAdiantadoBrl = Adiantamento?.ValorBrl ?? 0m;
        SaldoBrl = ValorAdiantadoBrl - TotalDespesasBrl;
    }

    private void GarantirEditavel()
    {
        if (!PodeEditar)
            throw new RegraNegocioException("PRESTACAO_BLOQUEADA",
                $"A prestação {Codigo} está {Status} e não pode ser alterada.");
    }

    private void GarantirStatus(StatusPrestacao esperado, string acao)
    {
        if (Status != esperado)
            throw new RegraNegocioException("STATUS_INVALIDO",
                $"Não é possível {acao} a prestação {Codigo}: status atual é {Status}, esperado {esperado}.");
    }

    private void GarantirSegregacao(Usuario usuario, string acao)
    {
        if (usuario.Id == SolicitanteId)
            throw new RegraNegocioException("SEGREGACAO_FUNCOES", $"Você não pode {acao} a sua própria prestação de contas.");
    }
}
