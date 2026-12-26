using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Models;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Api;

[ApiController, AllowAnonymous, IgnoreAntiforgeryToken]
[Tags("Acesso")]
[Route("api")]
public class AcessoApiController(UserManager<Usuario> usuarios, SignInManager<Usuario> acesso) : ControllerBase
{
    /// <summary>Troca e-mail e senha por um token que vale 1 hora.</summary>
    [HttpPost("entrar")]
    [ProducesResponseType<AccessTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Entrar(
        EntrarForm form, [FromServices] Demonstracao demonstracao, [FromServices] AppDbContext db)
    {
        await demonstracao.RestaurarSeVenceuAsync(db);
        var usuario = await usuarios.FindByEmailAsync(form.Email);
        if (usuario is null || !(await acesso.CheckPasswordSignInAsync(usuario, form.Senha, lockoutOnFailure: true)).Succeeded)
            return Problem("E-mail ou senha incorretos.", statusCode: StatusCodes.Status401Unauthorized);

        return SignIn(await acesso.CreateUserPrincipalAsync(usuario), DocumentacaoDaApi.EsquemaDoToken);
    }

    /// <summary>Dá um token de uma conta fictícia, sem senha. Só funciona no modo de demonstração.</summary>
    [HttpPost("entrar-na-demonstracao")]
    [ProducesResponseType<AccessTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> EntrarNaDemonstracao(
        [FromServices] Demonstracao demonstracao, [FromServices] AppDbContext db, bool tecnico = true)
    {
        if (!demonstracao.Ativa)
            return NotFound();

        var conta = await demonstracao.ObterContaAsync(tecnico, db);
        return SignIn(await acesso.CreateUserPrincipalAsync(conta), DocumentacaoDaApi.EsquemaDoToken);
    }
}
