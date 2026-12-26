using CentralChamados.Web.Infra;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Controllers;

/// <summary>Primeira tela depois do login.</summary>
public class PainelController(ChamadoService chamados, RelatorioService relatorios, TimeProvider relogio) : Controller
{
    public async Task<IActionResult> Index()
    {
        var usuario = User.ParaUsuarioAtual();
        var painel = await chamados.MontarPainelAsync(usuario);

        // Os rankings comparam clientes, então só a equipe vê.
        if (usuario.EhTecnico)
        {
            var hoje = relogio.HojeEmBrasilia();
            painel = painel with { Rankings = await relatorios.MontarRankingsAsync(usuario, hoje.AddDays(-29), hoje, quantos: 5) };
        }
        return View(painel);
    }
}
