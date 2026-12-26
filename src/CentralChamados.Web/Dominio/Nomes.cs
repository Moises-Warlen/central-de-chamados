using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace CentralChamados.Web.Dominio;

public static class Nomes
{
    /// <summary>Lê o nome em [Display]. Exemplo: EmAndamento vira "Em andamento".</summary>
    public static string Nome(this Enum valor) =>
        valor.GetType().GetField(valor.ToString())?.GetCustomAttribute<DisplayAttribute>()?.Name
            ?? valor.ToString();
}
