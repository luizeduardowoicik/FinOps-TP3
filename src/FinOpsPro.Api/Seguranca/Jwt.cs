using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FinOpsPro.Data.Domain;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FinOpsPro.Api.Seguranca;

public sealed class JwtOptions
{
    public const string Secao = "Jwt";

    public string Emissor { get; set; } = "FinOpsPro.Api";
    public string Audiencia { get; set; } = "FinOpsPro.Web";

    /// <summary>
    /// Chave HMAC (mínimo 32 caracteres). NÃO fica no Git: use
    /// dotnet user-secrets set "Jwt:Chave" "..." ou a variável Jwt__Chave.
    /// </summary>
    public string? Chave { get; set; }

    public int ExpiracaoHoras { get; set; } = 8;

    /// <summary>Resolve a chave; em desenvolvimento, sem chave configurada, gera uma aleatória por execução.</summary>
    public static byte[] ResolverChave(JwtOptions opcoes, IHostEnvironment env, ILogger logger)
    {
        if (!string.IsNullOrWhiteSpace(opcoes.Chave))
        {
            if (opcoes.Chave.Length < 32) throw new InvalidOperationException("Jwt:Chave deve ter no mínimo 32 caracteres.");
            return Encoding.UTF8.GetBytes(opcoes.Chave);
        }

        if (!env.IsDevelopment())
            throw new InvalidOperationException("Configure Jwt:Chave (user-secrets ou variável de ambiente Jwt__Chave).");

        logger.LogWarning("Jwt:Chave não configurada. Usando chave aleatória temporária: os tokens expiram ao reiniciar a API. " +
                          "Configure com: dotnet user-secrets set \"Jwt:Chave\" \"<texto com 32+ caracteres>\"");
        return RandomNumberGenerator.GetBytes(64);
    }
}

/// <summary>Chave de assinatura compartilhada entre a emissão e a validação dos tokens.</summary>
public sealed class ChaveJwt(byte[] bytes)
{
    public SymmetricSecurityKey Chave { get; } = new(bytes);
}

public class TokenService(IOptions<JwtOptions> opcoes, ChaveJwt chave, TimeProvider relogio)
{
    public (string Token, DateTime ExpiraEm) Gerar(Usuario usuario, IEnumerable<string> perfis)
    {
        var expira = relogio.GetUtcNow().UtcDateTime.AddHours(opcoes.Value.ExpiracaoHoras);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
            new(ClaimTypes.Name, usuario.Nome),
            new(ClaimTypes.Email, usuario.Email),
        };
        claims.AddRange(perfis.Select(p => new Claim(ClaimTypes.Role, p)));

        var descritor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expira,
            Issuer = opcoes.Value.Emissor,
            Audience = opcoes.Value.Audiencia,
            SigningCredentials = new SigningCredentials(chave.Chave, SecurityAlgorithms.HmacSha256)
        };
        return (new JsonWebTokenHandler().CreateToken(descritor), expira);
    }
}

public static class ClaimsPrincipalExtensions
{
    public static int UsuarioId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new AcessoNegadoException("Token sem identificação de usuário.");
}
