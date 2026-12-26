using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Controllers;

[AllowAnonymous, IgnoreAntiforgeryToken]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ErroController : Controller
{
    [Route("erro/{codigo:int}")]
    public IActionResult Index(int codigo) => View(codigo);
}
