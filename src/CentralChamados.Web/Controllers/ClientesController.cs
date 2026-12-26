using CentralChamados.Web.Dominio;
using CentralChamados.Web.Models;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Controllers;

[Authorize(Roles = Perfis.Tecnico)]
public class ClientesController(ClienteService clientes, ConviteService convites) : Controller
{
    public async Task<IActionResult> Index(string? busca, int pagina = 1)
    {
        ViewData["Busca"] = busca;
        return View(await clientes.ListarAsync(busca, pagina));
    }

    public async Task<IActionResult> Detalhes(int id)
    {
        var cliente = await clientes.ObterAsync(id);
        return cliente is null ? NotFound() : View(cliente);
    }

    public IActionResult Novo() => View("Formulario", new ClienteForm());

    [HttpPost]
    public async Task<IActionResult> Novo(ClienteForm form)
    {
        if (!ModelState.IsValid)
            return View("Formulario", form);

        var id = await clientes.CriarAsync(form);
        TempData["Sucesso"] = "Cliente cadastrado. Para ele abrir chamados, crie um acesso abaixo.";
        return RedirectToAction(nameof(Detalhes), new { id });
    }

    public async Task<IActionResult> Editar(int id)
    {
        var cliente = await clientes.ObterAsync(id);
        return cliente is null
            ? NotFound()
            : View("Formulario", new ClienteForm
            {
                Nome = cliente.Nome, Email = cliente.Email, Telefone = cliente.Telefone,
                Endereco = cliente.Endereco, Observacoes = cliente.Observacoes
            });
    }

    [HttpPost]
    public async Task<IActionResult> Editar(int id, ClienteForm form)
    {
        if (!ModelState.IsValid)
            return View("Formulario", form);
        return await ExecutarAsync(id, () => clientes.EditarAsync(id, form), "Cadastro alterado.");
    }

    [HttpPost]
    public Task<IActionResult> Ativar(int id) =>
        ExecutarAsync(id, () => clientes.AtivarAsync(id), "Cliente ativado.");

    [HttpPost]
    public Task<IActionResult> Desativar(int id) =>
        ExecutarAsync(id, () => clientes.DesativarAsync(id), "Cliente desativado. As contas dele não entram mais.");

    [HttpPost]
    public Task<IActionResult> Excluir(int id) =>
        ExecutarAsync(id, () => clientes.ExcluirAsync(id), "Cliente excluído.", voltarParaLista: true);

    [HttpPost]
    public Task<IActionResult> Anonimizar(int id) =>
        ExecutarAsync(id, () => clientes.AnonimizarAsync(id), "Dados pessoais apagados.");

    [HttpPost]
    public Task<IActionResult> Convidar(int id, ConviteForm form) =>
        ExecutarAsync(id, async () =>
        {
            if (await clientes.ObterAsync(id) is null)
                return false;
            TempData["Link"] = await convites.ConvidarAsync(form.Nome, form.Email, id, HttpContext);
            return true;
        }, "Acesso criado.");

    [HttpPost]
    public Task<IActionResult> ReenviarLink(int id, string usuarioId) =>
        ExecutarAsync(id, async () =>
        {
            // Confere se a conta é mesmo deste cliente.
            if ((await clientes.ObterAsync(id))?.Contas.Any(c => c.Id == usuarioId) != true)
                return false;
            (_, TempData["Link"]) = await convites.ReenviarAsync(usuarioId, HttpContext);
            return true;
        }, "Link novo criado.");

    private async Task<IActionResult> ExecutarAsync(
        int id, Func<Task<bool>> acao, string sucesso, bool voltarParaLista = false)
    {
        if (!ModelState.IsValid)
        {
            TempData["Erro"] = ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage;
            return RedirectToAction(nameof(Detalhes), new { id });
        }

        try
        {
            if (!await acao())
                return NotFound();
            TempData["Sucesso"] = sucesso;
            if (voltarParaLista)
                return RedirectToAction(nameof(Index));
        }
        catch (RegraDeNegocioException erro)
        {
            TempData["Erro"] = erro.Message;
        }

        return RedirectToAction(nameof(Detalhes), new { id });
    }
}
