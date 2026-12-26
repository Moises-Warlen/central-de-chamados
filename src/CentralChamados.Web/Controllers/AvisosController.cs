using CentralChamados.Web.Componentes;
using CentralChamados.Web.Infra;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Controllers;

public class AvisosController(AvisoService avisos) : Controller
{
    public async Task<IActionResult> Index() => View(await avisos.ListarAsync(User.ParaUsuarioAtual()));

    /// <summary>Só o sino, para o navegador atualizar sem recarregar a página.</summary>
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Sino() => ViewComponent(typeof(SinoViewComponent));

    [HttpPost]
    public async Task<IActionResult> MarcarComoLidos()
    {
        await avisos.MarcarComoLidosAsync(User.ParaUsuarioAtual());
        return RedirectToAction(nameof(Index));
    }
}
