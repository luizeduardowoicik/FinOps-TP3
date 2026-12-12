using FinOpsPro.Api.Dtos;
using FinOpsPro.Api.Seguranca;
using FinOpsPro.Api.Servicos;
using FinOpsPro.Data.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinOpsPro.Api.Controllers;

[ApiController]
[Route("api/adiantamentos")]
[Authorize]
[Produces("application/json")]
public class AdiantamentosController(AdiantamentoService servico) : ControllerBase
{
    /// <summary>[Autenticado] Lista adiantamentos. escopo: meus | pendentes | todos.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AdiantamentoDto>>> Listar([FromQuery] string? escopo, CancellationToken ct) =>
        Ok(await servico.ListarAsync(User, escopo, ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdiantamentoDto>> Obter(int id, CancellationToken ct) =>
        Ok(await servico.ObterAsync(id, User, ct));

    /// <summary>[Solicitante] Pede adiantamento (bloqueado se houver prestação vencida).</summary>
    [HttpPost]
    [Authorize(Roles = Perfis.Solicitante)]
    public async Task<ActionResult<AdiantamentoDto>> Criar(NovoAdiantamentoRequest req, CancellationToken ct)
    {
        var criado = await servico.CriarAsync(User.UsuarioId(), req, ct);
        return CreatedAtAction(nameof(Obter), new { id = criado.Id }, criado);
    }

    /// <summary>[Aprovador] Aprova (não pode ser o próprio solicitante).</summary>
    [HttpPost("{id:int}/aprovar")]
    [Authorize(Roles = Perfis.Aprovador)]
    public async Task<ActionResult<AdiantamentoDto>> Aprovar(int id, DecisaoRequest req, CancellationToken ct) =>
        Ok(await servico.AprovarAsync(id, User.UsuarioId(), req.Comentario, ct));

    /// <summary>[Aprovador] Rejeita com motivo obrigatório.</summary>
    [HttpPost("{id:int}/rejeitar")]
    [Authorize(Roles = Perfis.Aprovador)]
    public async Task<ActionResult<AdiantamentoDto>> Rejeitar(int id, DecisaoRequest req, CancellationToken ct) =>
        Ok(await servico.RejeitarAsync(id, User.UsuarioId(), req.Comentario, ct));

    /// <summary>[Financeiro] Paga: consulta a PTAX da data do pagamento e define o vencimento da prestação.</summary>
    [HttpPost("{id:int}/pagar")]
    [Authorize(Roles = Perfis.Financeiro)]
    public async Task<ActionResult<AdiantamentoDto>> Pagar(int id, PagarAdiantamentoRequest req, CancellationToken ct) =>
        Ok(await servico.PagarAsync(id, User.UsuarioId(), req.DataPagamento, ct));
}
