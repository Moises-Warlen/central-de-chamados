using System.Text;
using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace CentralChamados.Web.Servicos;

/// <summary>
/// Cria contas por convite. Não existe cadastro aberto: a pessoa recebe um link, que vale 24 horas,
/// e escolhe a própria senha. O mesmo link serve para recuperar a senha.
/// </summary>
public class ConviteService(
    AppDbContext db, UserManager<Usuario> usuarios, IEnviadorDeEmail email,
    Demonstracao demonstracao, LinkGenerator links, IConfiguration configuracao)
{
    /// <summary>Sem servidor de e-mail, devolve o link para o técnico entregar. Com servidor, envia e devolve null.</summary>
    public async Task<string?> ConvidarAsync(string nome, string enderecoDeEmail, int? clienteId, HttpContext contexto)
    {
        if (demonstracao.Ativa)
            throw new RegraDeNegocioException("Na demonstração, os convites ficam desligados.");
        if (clienteId is not null && !await db.Clientes.AnyAsync(c => c.Id == clienteId && c.Ativo))
            throw new RegraDeNegocioException("Ative o cliente antes de convidar.");

        enderecoDeEmail = enderecoDeEmail.Trim();
        var usuario = new Usuario
        {
            UserName = enderecoDeEmail,
            Email = enderecoDeEmail,
            NomeCompleto = nome.Trim(),
            ClienteId = clienteId
        };
        Verificar(await usuarios.CreateAsync(usuario));
        Verificar(await usuarios.AddToRoleAsync(usuario, clienteId is null ? Perfis.Tecnico : Perfis.Cliente));

        return await EnviarLinkAsync(usuario, contexto);
    }

    /// <summary>Manda um link novo para quem perdeu o convite ou a senha. Retorna false se a conta não existe.</summary>
    public async Task<(bool Existe, string? Link)> ReenviarAsync(string usuarioId, HttpContext contexto)
    {
        if (demonstracao.Ativa)
            throw new RegraDeNegocioException("Na demonstração, os convites ficam desligados.");

        var usuario = await usuarios.FindByIdAsync(usuarioId);
        return usuario is null ? (false, null) : (true, await EnviarLinkAsync(usuario, contexto));
    }

    public async Task<string> CriarLinkAsync(Usuario usuario, HttpContext contexto)
    {
        var token = WebEncoders.Base64UrlEncode(
            Encoding.UTF8.GetBytes(await usuarios.GeneratePasswordResetTokenAsync(usuario)));
        var valores = new { conta = usuario.Id, token };

        // O endereço vem da configuração, para um pedido falso não trocar o site do link enviado.
        return configuracao["Site:Endereco"] is { Length: > 0 } site
            ? site.TrimEnd('/') + links.GetPathByAction("DefinirSenha", "Conta", valores)
            : links.GetUriByAction(contexto, "DefinirSenha", "Conta", valores)!;
    }

    public async Task<IdentityResult> DefinirSenhaAsync(string usuarioId, string tokenDoLink, string senha)
    {
        var usuario = await usuarios.FindByIdAsync(usuarioId);
        if (usuario is null || !TentarLer(tokenDoLink, out var token))
            return IdentityResult.Failed(usuarios.ErrorDescriber.InvalidToken());

        var resultado = await usuarios.ResetPasswordAsync(usuario, token, senha);
        if (resultado.Succeeded)
        {
            // O link chegou pelo e-mail, então o endereço está confirmado.
            if (email.Configurado)
                usuario.EmailConfirmed = true;
            usuario.LockoutEnd = null;
            await usuarios.UpdateAsync(usuario);
        }
        return resultado;
    }

    private async Task<string?> EnviarLinkAsync(Usuario usuario, HttpContext contexto)
    {
        var link = await CriarLinkAsync(usuario, contexto);
        if (!email.Configurado)
            return link;

        try
        {
            await email.EnviarAsync(Mensagens.Convite(usuario, link));
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            throw new RegraDeNegocioException(
                "A conta foi criada, mas o e-mail não saiu. Confira o servidor de e-mail e envie o link de novo.");
        }
        return null;
    }

    private static bool TentarLer(string tokenDoLink, out string token)
    {
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(tokenDoLink));
            return true;
        }
        catch (FormatException)
        {
            token = "";
            return false;
        }
    }

    private static void Verificar(IdentityResult resultado)
    {
        if (!resultado.Succeeded)
            throw new RegraDeNegocioException(resultado.Errors.First().Description);
    }
}
