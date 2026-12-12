using FinOpsPro.Api.Servicos;
using FinOpsPro.Data.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Api.Infra;

/// <summary>
/// Converte exceções em ProblemDetails (RFC 7807). Para regras de negócio,
/// devolve o código da regra em "regra" — a interface mostra qual regra impediu a operação.
/// </summary>
public sealed class TratadorExcecoes(ILogger<TratadorExcecoes> logger, IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception ex, CancellationToken ct)
    {
        var (status, titulo, regra) = Classificar(ex);

        if (status >= 500 && ex is not ServicoExternoIndisponivelException)
            logger.LogError(ex, "Erro não tratado em {Path}", http.Request.Path);
        else
            logger.LogInformation("{Status} {Titulo}: {Mensagem}", status, titulo, ex.Message);

        var detalhe = status == StatusCodes.Status500InternalServerError
            ? "Ocorreu um erro inesperado. Tente novamente."
            : ex is DbUpdateConcurrencyException
                ? "O registro foi alterado por outra pessoa. Recarregue e tente novamente."
                : ex.Message;

        var problema = new ProblemDetails { Status = status, Title = titulo, Detail = detalhe, Instance = http.Request.Path };
        if (regra is not null) problema.Extensions["regra"] = regra;
        if (ex is ServicoExternoIndisponivelException s) problema.Extensions["servico"] = s.Servico;

        http.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = problema,
            Exception = ex
        });
    }

    private static (int Status, string Titulo, string? Regra) Classificar(Exception ex) => ex switch
    {
        EntradaInvalidaException => (StatusCodes.Status400BadRequest, "Entrada inválida", null),
        NaoAutenticadoException => (StatusCodes.Status401Unauthorized, "Não autenticado", null),
        AcessoNegadoException => (StatusCodes.Status403Forbidden, "Acesso negado", null),
        NaoEncontradoException => (StatusCodes.Status404NotFound, "Não encontrado", null),
        RegraNegocioException r => (StatusCodes.Status422UnprocessableEntity, "Regra de negócio", r.Codigo),
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Conflito de edição", "CONCORRENCIA"),
        ServicoExternoIndisponivelException => (StatusCodes.Status503ServiceUnavailable, "Serviço externo indisponível", null),
        _ => (StatusCodes.Status500InternalServerError, "Erro inesperado", null)
    };
}
