using FinOpsPro.Api.Dtos;
using FinOpsPro.Api.Seguranca;
using FinOpsPro.Api.Servicos;
using FinOpsPro.Data.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinOpsPro.Api.Controllers;

[ApiController]
[Route("api/prestacoes")]
[Authorize]
[Produces("application/json")]
public class PrestacoesController(PrestacaoService servico, RelatorioService relatorios) : ControllerBase
{
    /// <summary>[Autenticado] Lista prestações. escopo: minhas | pendentes | todas.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PrestacaoResumoDto>>> Listar([FromQuery] string? escopo, CancellationToken ct) =>
        Ok(await servico.ListarAsync(User, escopo, ct));

    /// <summary>[Autenticado] Detalhe com despesas, aprovações, histórico e pagamentos.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<PrestacaoDetalheDto>> Obter(int id, CancellationToken ct) =>
        Ok(await servico.ObterAsync(id, User, ct));

    /// <summary>[Solicitante] Abre prestação (opcionalmente vinculada a um adiantamento pago).</summary>
    [HttpPost]
    [Authorize(Roles = Perfis.Solicitante)]
    public async Task<ActionResult<PrestacaoDetalheDto>> Criar(NovaPrestacaoRequest req, CancellationToken ct)
    {
        var criada = await servico.CriarAsync(User.UsuarioId(), req, ct);
        return CreatedAtAction(nameof(Obter), new { id = criada.Id }, criada);
    }

    /// <summary>[Solicitante] Lança despesa: busca a PTAX da data, registra taxa e data usadas e converte para BRL.</summary>
    [HttpPost("{id:int}/despesas")]
    [Authorize(Roles = Perfis.Solicitante)]
    [ProducesResponseType<PrestacaoDetalheDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<PrestacaoDetalheDto>> AdicionarDespesa(int id, NovaDespesaRequest req, CancellationToken ct) =>
        Ok(await servico.AdicionarDespesaAsync(id, User.UsuarioId(), req, ct));

    /// <summary>[Solicitante] Registra/substitui o comprovante (Recibo ou NotaFiscal) de uma despesa.</summary>
    [HttpPut("{id:int}/despesas/{despesaId:int}/comprovante")]
    [Authorize(Roles = Perfis.Solicitante)]
    public async Task<ActionResult<PrestacaoDetalheDto>> Comprovante(int id, int despesaId, ComprovanteRequest req, CancellationToken ct) =>
        Ok(await servico.RegistrarComprovanteAsync(id, despesaId, User.UsuarioId(), req, ct));

    /// <summary>[Solicitante] Remove despesa (só em rascunho ou rejeitada).</summary>
    [HttpDelete("{id:int}/despesas/{despesaId:int}")]
    [Authorize(Roles = Perfis.Solicitante)]
    public async Task<ActionResult<PrestacaoDetalheDto>> RemoverDespesa(int id, int despesaId, CancellationToken ct) =>
        Ok(await servico.RemoverDespesaAsync(id, despesaId, User.UsuarioId(), ct));

    /// <summary>[Solicitante] Envia para aprovação (exige comprovantes e justificativas da política).</summary>
    [HttpPost("{id:int}/enviar")]
    [Authorize(Roles = Perfis.Solicitante)]
    public async Task<ActionResult<PrestacaoDetalheDto>> Enviar(int id, CancellationToken ct) =>
        Ok(await servico.EnviarAsync(id, User.UsuarioId(), ct));

    /// <summary>[Aprovador] Aprova a prestação (segregação de funções).</summary>
    [HttpPost("{id:int}/aprovar")]
    [Authorize(Roles = Perfis.Aprovador)]
    public async Task<ActionResult<PrestacaoDetalheDto>> Aprovar(int id, DecisaoRequest req, CancellationToken ct) =>
        Ok(await servico.AprovarAsync(id, User.UsuarioId(), req.Comentario, ct));

    /// <summary>[Aprovador] Rejeita com motivo; a prestação volta a ser editável.</summary>
    [HttpPost("{id:int}/rejeitar")]
    [Authorize(Roles = Perfis.Aprovador)]
    public async Task<ActionResult<PrestacaoDetalheDto>> Rejeitar(int id, DecisaoRequest req, CancellationToken ct) =>
        Ok(await servico.RejeitarAsync(id, User.UsuarioId(), req.Comentario, ct));

    /// <summary>[Financeiro] Finaliza: reconcilia, baixa o adiantamento e gera reembolso/devolução com vencimento.</summary>
    [HttpPost("{id:int}/finalizar")]
    [Authorize(Roles = Perfis.Financeiro)]
    public async Task<ActionResult<PrestacaoDetalheDto>> Finalizar(int id, CancellationToken ct) =>
        Ok(await servico.FinalizarAsync(id, User.UsuarioId(), ct));

    /// <summary>[Autenticado] Relatório de reconciliação adiantamento × despesas.</summary>
    [HttpGet("{id:int}/reconciliacao")]
    public async Task<ActionResult<ReconciliacaoDto>> Reconciliacao(int id, CancellationToken ct) =>
        Ok(await relatorios.ReconciliacaoAsync(id, User, ct));
}
