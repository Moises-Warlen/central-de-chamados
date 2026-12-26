using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Email;
using CentralChamados.Web.Models;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Controllers;

public class ContaController(
    UserManager<Usuario> usuarios, SignInManager<Usuario> acesso, ConviteService convites,
    FilaDeEmail fila, Demonstracao demonstracao) : Controller
{
    [AllowAnonymous]
    public IActionResult Entrar(string? returnUrl = null)
    {
        // Quem abriu o endereço antes da primeira publicação pode ter guardado a página provisória do Azure.
        // Na primeira visita, o navegador recebe a ordem de apagar as páginas guardadas deste site.
        if (demonstracao.Ativa && !Request.Cookies.ContainsKey("paginas-limpas"))
        {
            Response.Headers["Clear-Site-Data"] = "\"cache\"";
            Response.Cookies.Append("paginas-limpas", "1", new CookieOptions
            {
                MaxAge = TimeSpan.FromDays(365), HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax
            });
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View(new EntrarForm());
    }

    [HttpPost, AllowAnonymous]
    public async Task<IActionResult> Entrar(EntrarForm form, [FromServices] AppDbContext db, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid)
            return View(form);

        await demonstracao.RestaurarSeVenceuAsync(db);

        // lockoutOnFailure: depois de 5 senhas erradas, a conta fica bloqueada por 5 minutos.
        var resultado = await acesso.PasswordSignInAsync(
            form.Email, form.Senha, isPersistent: false, lockoutOnFailure: true);

        if (!resultado.Succeeded)
        {
            // A mesma mensagem em todos os casos, para não revelar quais e-mails têm conta.
            ModelState.AddModelError("", "E-mail ou senha incorretos. Depois de várias tentativas, aguarde 5 minutos.");
            return View(form);
        }

        // Só redireciona para endereços do próprio site.
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Index", "Painel");
    }

    /// <summary>Entra sem senha em uma conta fictícia. Só existe no modo de demonstração.</summary>
    [HttpPost, AllowAnonymous]
    public async Task<IActionResult> EntrarNaDemonstracao(bool tecnico, [FromServices] AppDbContext db)
    {
        if (!demonstracao.Ativa)
            return NotFound();

        await acesso.SignInAsync(await demonstracao.ObterContaAsync(tecnico, db), isPersistent: false);
        return RedirectToAction("Index", "Painel");
    }

    [AllowAnonymous]
    public IActionResult EsqueciSenha() => demonstracao.Ativa ? NotFound() : View(new EsqueciSenhaForm());

    [HttpPost, AllowAnonymous]
    public async Task<IActionResult> EsqueciSenha(EsqueciSenhaForm form)
    {
        if (demonstracao.Ativa)
            return NotFound();
        if (!ModelState.IsValid)
            return View(form);

        var usuario = await usuarios.FindByEmailAsync(form.Email);
        if (usuario is { EmailConfirmed: true })
            fila.Adicionar(Mensagens.Recuperacao(usuario, await convites.CriarLinkAsync(usuario, HttpContext)));

        // A mesma resposta com ou sem conta.
        TempData["Sucesso"] = "Se este e-mail tiver uma conta, o link para trocar a senha chega em alguns minutos.";
        return RedirectToAction(nameof(Entrar));
    }

    [AllowAnonymous]
    public IActionResult DefinirSenha(string conta, string token) =>
        View(new DefinirSenhaForm { Conta = conta, Token = token });

    [HttpPost, AllowAnonymous]
    public async Task<IActionResult> DefinirSenha(DefinirSenhaForm form)
    {
        if (!ModelState.IsValid)
            return View(form);

        var resultado = await convites.DefinirSenhaAsync(form.Conta, form.Token, form.Senha);
        if (!resultado.Succeeded)
        {
            foreach (var erro in resultado.Errors)
                ModelState.AddModelError("", erro.Description);
            return View(form);
        }

        TempData["Sucesso"] = "Senha criada. Agora é só entrar.";
        return RedirectToAction(nameof(Entrar));
    }

    public IActionResult TrocarSenha() => demonstracao.Ativa ? NotFound() : View(new TrocarSenhaForm());

    [HttpPost]
    public async Task<IActionResult> TrocarSenha(TrocarSenhaForm form)
    {
        if (demonstracao.Ativa)
            return NotFound();
        if (!ModelState.IsValid)
            return View(form);

        var usuario = (await usuarios.GetUserAsync(User))!;
        var resultado = await usuarios.ChangePasswordAsync(usuario, form.SenhaAtual, form.Senha);
        if (!resultado.Succeeded)
        {
            foreach (var erro in resultado.Errors)
                ModelState.AddModelError("", erro.Description);
            return View(form);
        }

        await acesso.RefreshSignInAsync(usuario); // mantém esta sessão e derruba as outras
        TempData["Sucesso"] = "Senha trocada.";
        return RedirectToAction("Index", "Chamados");
    }

    [HttpPost]
    public async Task<IActionResult> Sair()
    {
        await acesso.SignOutAsync();
        return RedirectToAction(nameof(Entrar));
    }
}
