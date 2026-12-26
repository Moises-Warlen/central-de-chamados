using CentralChamados.Web.Infra;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Componentes;

/// <summary>O sino do topo: quantos avisos faltam ler e os mais recentes.</summary>
public class SinoViewComponent(AvisoService avisos) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var usuario = HttpContext.User.ParaUsuarioAtual();
        return View(new Sino(await avisos.ContarNaoLidosAsync(usuario), await avisos.ListarAsync(usuario, 6)));
    }
}
