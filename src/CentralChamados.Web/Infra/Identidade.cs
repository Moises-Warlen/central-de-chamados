using System.Security.Claims;
using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CentralChamados.Web.Infra;

/// <summary>Guarda no login a qual cliente a pessoa pertence.</summary>
public class FabricaDeClaims(
    UserManager<Usuario> usuarios, RoleManager<IdentityRole> perfis, IOptions<IdentityOptions> opcoes)
    : UserClaimsPrincipalFactory<Usuario, IdentityRole>(usuarios, perfis, opcoes)
{
    public const string ClienteId = "cliente_id";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(Usuario usuario)
    {
        var identidade = await base.GenerateClaimsAsync(usuario);
        if (usuario.ClienteId is { } id)
            identidade.AddClaim(new Claim(ClienteId, id.ToString()));
        return identidade;
    }
}

/// <summary>Impede o login de quem pertence a um cliente inativo.</summary>
public class GerenciadorDeLogin(
    UserManager<Usuario> usuarios, IHttpContextAccessor contexto, IUserClaimsPrincipalFactory<Usuario> claims,
    IOptions<IdentityOptions> opcoes, ILogger<SignInManager<Usuario>> log, IAuthenticationSchemeProvider esquemas,
    IUserConfirmation<Usuario> confirmacao, AppDbContext db)
    : SignInManager<Usuario>(usuarios, contexto, claims, opcoes, log, esquemas, confirmacao)
{
    public override async Task<bool> CanSignInAsync(Usuario usuario) =>
        await base.CanSignInAsync(usuario)
        && (usuario.ClienteId is null || await db.Clientes.AnyAsync(c => c.Id == usuario.ClienteId && c.Ativo));
}
