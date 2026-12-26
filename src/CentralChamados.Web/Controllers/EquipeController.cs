using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;
using CentralChamados.Web.Models;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Controllers;

[Authorize(Roles = Perfis.Tecnico)]
public class EquipeController(
    UserManager<Usuario> usuarios, ConviteService convites, Demonstracao demonstracao) : Controller
{
    public async Task<IActionResult> Index() =>
        View((await usuarios.GetUsersInRoleAsync(Perfis.Tecnico)).OrderBy(u => u.NomeCompleto).ToList());

    [HttpPost]
    public Task<IActionResult> Convidar(ConviteForm form) =>
        ExecutarAsync(async () =>
        {
            TempData["Link"] = await convites.ConvidarAsync(form.Nome, form.Email, clienteId: null, HttpContext);
            return true;
        }, "Técnico adicionado.");

    [HttpPost]
    public Task<IActionResult> ReenviarLink(string usuarioId) =>
        ExecutarAsync(async () =>
        {
            if (await ObterTecnicoAsync(usuarioId) is null)
                return false;
            (_, TempData["Link"]) = await convites.ReenviarAsync(usuarioId, HttpContext);
            return true;
        }, "Link novo criado.");

    /// <summary>Tira o acesso, mas mantém o nome nos chamados que a pessoa atendeu.</summary>
    [HttpPost]
    public Task<IActionResult> Remover(string usuarioId) =>
        ExecutarAsync(async () =>
        {
            if (demonstracao.Ativa)
                throw new RegraDeNegocioException("Na demonstração, a equipe não pode ser alterada.");
            if (usuarioId == User.ParaUsuarioAtual().Id)
                throw new RegraDeNegocioException("Você não pode remover o próprio acesso.");
            if (await ObterTecnicoAsync(usuarioId) is not { } tecnico)
                return false;

            await usuarios.RemoveFromRoleAsync(tecnico, Perfis.Tecnico);
            await usuarios.RemovePasswordAsync(tecnico); // também encerra as sessões abertas
            return true;
        }, "Acesso removido.");

    private async Task<Usuario?> ObterTecnicoAsync(string id) =>
        await usuarios.FindByIdAsync(id) is { } usuario && await usuarios.IsInRoleAsync(usuario, Perfis.Tecnico)
            ? usuario
            : null;

    private async Task<IActionResult> ExecutarAsync(Func<Task<bool>> acao, string sucesso)
    {
        if (!ModelState.IsValid)
        {
            TempData["Erro"] = ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage;
            return RedirectToAction(nameof(Index));
        }

        try
        {
            if (!await acao())
                return NotFound();
            TempData["Sucesso"] = sucesso;
        }
        catch (RegraDeNegocioException erro)
        {
            TempData["Erro"] = erro.Message;
        }

        return RedirectToAction(nameof(Index));
    }
}
