using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Data.Domain;

/// <summary>
/// Valor entregue antes da viagem, em qualquer moeda.
/// Fluxo: Solicitado → Aprovado (aprovador) → Pago (financeiro, com PTAX da data) → Prestado.
/// </summary>
public class Adiantamento : EntidadeBase
{
    [Required, StringLength(20)]
    public string Codigo { get; private set; } = string.Empty;

    public int SolicitanteId { get; private set; }
    public Usuario? Solicitante { get; private set; }

    public int? ViagemId { get; private set; }
    public Viagem? Viagem { get; private set; }

    public int MoedaId { get; private set; }
    public Moeda? Moeda { get; private set; }

    [Precision(18, 2), Range(0.01, 10_000_000)]
    public decimal ValorSolicitado { get; private set; }

    [Required, StringLength(300, MinimumLength = 5)]
    public string Justificativa { get; private set; } = string.Empty;

    public StatusAdiantamento Status { get; private set; } = StatusAdiantamento.Solicitado;

    /// <summary>Cotação usada no pagamento (nula quando a moeda é BRL).</summary>
    public int? CotacaoCambioId { get; private set; }
    public CotacaoCambio? CotacaoCambio { get; private set; }

    [Precision(18, 6)]
    public decimal? TaxaAplicada { get; private set; }

    public DateOnly? DataTaxa { get; private set; }

    [StringLength(400)]
    public string? RegraCambio { get; private set; }

    [Precision(18, 2)]
    public decimal? ValorBrl { get; private set; }

    public DateOnly? DataPagamento { get; private set; }

    /// <summary>Vencimento: até quando a prestação de contas deve ser finalizada.</summary>
    public DateOnly? DataLimitePrestacao { get; private set; }

    [Timestamp]
    public byte[]? RowVersion { get; private set; }

    public ICollection<Aprovacao> Aprovacoes { get; private set; } = new List<Aprovacao>();
    public ICollection<Pagamento> Pagamentos { get; private set; } = new List<Pagamento>();

    /// <summary>1:1 — a prestação de contas que liquida este adiantamento.</summary>
    public PrestacaoContas? PrestacaoContas { get; private set; }

    private Adiantamento() { }

    public Adiantamento(string codigo, Usuario solicitante, Moeda moeda, decimal valor, string justificativa, Viagem? viagem)
    {
        if (valor <= 0) throw new EntradaInvalidaException("O valor do adiantamento deve ser maior que zero.");
        if (string.IsNullOrWhiteSpace(justificativa) || justificativa.Trim().Length < 5)
            throw new EntradaInvalidaException("Informe uma justificativa (mínimo 5 caracteres).");
        if (viagem is not null && viagem.SolicitanteId != solicitante.Id)
            throw new AcessoNegadoException("A viagem informada pertence a outro colaborador.");

        Codigo = codigo;
        Solicitante = solicitante;
        SolicitanteId = solicitante.Id;
        Moeda = moeda;
        MoedaId = moeda.Id;
        ValorSolicitado = decimal.Round(valor, 2, MidpointRounding.AwayFromZero);
        Justificativa = justificativa.Trim();
        Viagem = viagem;
        ViagemId = viagem?.Id;
    }

    public void Aprovar(Usuario aprovador, string? comentario)
    {
        GarantirStatus(StatusAdiantamento.Solicitado, "aprovar");
        GarantirSegregacao(aprovador);
        Status = StatusAdiantamento.Aprovado;
        Aprovacoes.Add(Aprovacao.ParaAdiantamento(this, aprovador, DecisaoAprovacao.Aprovado, comentario));
    }

    public void Rejeitar(Usuario aprovador, string comentario)
    {
        GarantirStatus(StatusAdiantamento.Solicitado, "rejeitar");
        GarantirSegregacao(aprovador);
        if (string.IsNullOrWhiteSpace(comentario))
            throw new RegraNegocioException("REJEICAO_SEM_MOTIVO", "Informe o motivo da rejeição.");
        Status = StatusAdiantamento.Rejeitado;
        Aprovacoes.Add(Aprovacao.ParaAdiantamento(this, aprovador, DecisaoAprovacao.Rejeitado, comentario));
    }

    /// <summary>
    /// Financeiro registra a saída do dinheiro. A taxa é a PTAX da data do pagamento
    /// (ou 1 para BRL). Gera um Pagamento do tipo Adiantamento já liquidado.
    /// </summary>
    public Pagamento RegistrarPagamento(Usuario financeiro, CotacaoCambio? cotacao, decimal taxa, DateOnly dataTaxa,
        string regraCambio, DateOnly dataPagamento, DateOnly dataLimitePrestacao)
    {
        GarantirStatus(StatusAdiantamento.Aprovado, "pagar");
        if (financeiro.Id == SolicitanteId)
            throw new RegraNegocioException("SEGREGACAO_FUNCOES", "O financeiro não pode pagar o próprio adiantamento.");
        if (Moeda is { EhReal: false } && cotacao is null)
            throw new RegraNegocioException("COTACAO_OBRIGATORIA", "Adiantamento em moeda estrangeira exige cotação registrada.");
        if (taxa <= 0) throw new EntradaInvalidaException("Taxa de câmbio inválida.");

        CotacaoCambio = cotacao;
        CotacaoCambioId = cotacao?.Id;
        TaxaAplicada = taxa;
        DataTaxa = dataTaxa;
        RegraCambio = regraCambio;
        ValorBrl = decimal.Round(ValorSolicitado * taxa, 2, MidpointRounding.AwayFromZero);
        DataPagamento = dataPagamento;
        DataLimitePrestacao = dataLimitePrestacao;
        Status = StatusAdiantamento.Pago;

        var pagamento = Pagamento.DeAdiantamento(this, ValorBrl.Value, dataPagamento);
        Pagamentos.Add(pagamento);
        return pagamento;
    }

    internal void MarcarPrestado()
    {
        GarantirStatus(StatusAdiantamento.Pago, "prestar contas de");
        Status = StatusAdiantamento.Prestado;
    }

    /// <summary>Pago e com a data limite da prestação vencida.</summary>
    public bool EstaVencido(DateOnly hoje) =>
        Status == StatusAdiantamento.Pago && DataLimitePrestacao is { } limite && limite < hoje;

    private void GarantirStatus(StatusAdiantamento esperado, string acao)
    {
        if (Status != esperado)
            throw new RegraNegocioException("STATUS_INVALIDO",
                $"Não é possível {acao} o adiantamento {Codigo}: status atual é {Status}, esperado {esperado}.");
    }

    private void GarantirSegregacao(Usuario aprovador)
    {
        if (aprovador.Id == SolicitanteId)
            throw new RegraNegocioException("SEGREGACAO_FUNCOES", "Um aprovador não pode decidir sobre o próprio adiantamento.");
    }
}
