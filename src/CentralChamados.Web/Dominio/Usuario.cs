using Microsoft.AspNetCore.Identity;

namespace CentralChamados.Web.Dominio;

// IdentityUser já traz e-mail, hash da senha e bloqueio por tentativas.
public class Usuario : IdentityUser
{
    public string NomeCompleto { get; set; } = "";

    // Preenchido nas contas de clientes. Os técnicos não têm cliente.
    public int? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }
}
