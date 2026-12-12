using FinOpsPro.Api.Dtos;
using FinOpsPro.Api.Seguranca;
using FinOpsPro.Data;
using FinOpsPro.Data.Seguranca;
using Microsoft.EntityFrameworkCore;

namespace FinOpsPro.Api.Servicos;

public class AuthService(FinOpsDbContext db, TokenService tokens)
{
    public async Task<LoginResponse> LoginAsync(LoginRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var usuario = await db.Usuarios.AsNoTracking()
            .Include(u => u.Departamento)
            .Include(u => u.Perfis).ThenInclude(p => p.Perfil)
            .FirstOrDefaultAsync(u => u.Email == email, ct);

        if (usuario is null || !usuario.Ativo || !SenhaHasher.Verificar(req.Senha, usuario.SenhaHash))
            throw new NaoAutenticadoException("E-mail ou senha inválidos.");

        var perfis = usuario.Perfis.Select(p => p.Perfil!.Nome).OrderBy(n => n).ToList();
        var (token, expira) = tokens.Gerar(usuario, perfis);
        return new LoginResponse(token, expira,
            new UsuarioDto(usuario.Id, usuario.Nome, usuario.Email, usuario.Departamento?.Nome ?? "", perfis));
    }

    public async Task<UsuarioDto> MeAsync(int id, CancellationToken ct)
    {
        var u = await db.Usuarios.AsNoTracking()
                    .Include(x => x.Departamento)
                    .Include(x => x.Perfis).ThenInclude(p => p.Perfil)
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NaoAutenticadoException("Usuário do token não existe mais.");
        return new UsuarioDto(u.Id, u.Nome, u.Email, u.Departamento?.Nome ?? "",
            u.Perfis.Select(p => p.Perfil!.Nome).OrderBy(n => n).ToList());
    }
}
