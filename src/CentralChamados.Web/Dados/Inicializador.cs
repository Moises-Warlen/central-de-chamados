using CentralChamados.Web.Dominio;
using Microsoft.AspNetCore.Identity;

namespace CentralChamados.Web.Dados;

/// <summary>Cria os perfis e o primeiro técnico quando o sistema inicia.</summary>
public static class Inicializador
{
    public static async Task ExecutarAsync(IServiceProvider servicos, IConfiguration configuracao)
    {
        var perfis = servicos.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var perfil in new[] { Perfis.Cliente, Perfis.Tecnico })
        {
            if (!await perfis.RoleExistsAsync(perfil))
                Verificar(await perfis.CreateAsync(new IdentityRole(perfil)));
        }

        var demonstracao = servicos.GetRequiredService<Demonstracao>();
        if (demonstracao.Ativa)
        {
            await demonstracao.PrepararAsync(servicos);
            return;
        }

        // O e-mail e a senha vêm dos segredos do usuário ou de variáveis de ambiente, nunca do código.
        var email = configuracao["TecnicoInicial:Email"];
        var senha = configuracao["TecnicoInicial:Senha"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(senha))
            return;

        var usuarios = servicos.GetRequiredService<UserManager<Usuario>>();
        if (await usuarios.FindByEmailAsync(email) is not null)
            return;

        var tecnico = new Usuario
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            NomeCompleto = configuracao["TecnicoInicial:Nome"] ?? "Técnico"
        };
        Verificar(await usuarios.CreateAsync(tecnico, senha));
        Verificar(await usuarios.AddToRoleAsync(tecnico, Perfis.Tecnico));
    }

    internal static void Verificar(IdentityResult resultado)
    {
        if (!resultado.Succeeded)
            throw new InvalidOperationException(string.Join(" ", resultado.Errors.Select(e => e.Description)));
    }
}
