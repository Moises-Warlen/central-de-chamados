using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CentralChamados.Web.Controllers;

[AllowAnonymous]
public class PrivacidadeController : Controller
{
    public IActionResult Index() => View();
}
