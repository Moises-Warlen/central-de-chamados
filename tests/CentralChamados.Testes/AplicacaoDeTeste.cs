using System.Net;
using System.Text.RegularExpressions;
using CentralChamados.Web.Dados;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CentralChamados.Testes;

/// <summary>Inicia o sistema inteiro na memória, trocando o SQL Server por SQLite.</summary>
public class AplicacaoDeTeste : WebApplicationFactory<Program>
{
    public const string EmailTecnico = "tecnico@exemplo.test";
    public const string Senha = "senha-so-de-teste";

    private readonly SqliteConnection _conexao = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _conexao.Open();
        using (var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options))
            db.Database.EnsureCreated();

        builder.UseEnvironment("Testes");
        builder.UseSetting("TecnicoInicial:Email", EmailTecnico);
        builder.UseSetting("TecnicoInicial:Senha", Senha);
        builder.UseSetting("Limites:EnviosPorMinuto", "1000");
        builder.ConfigureServices(servicos =>
        {
            servicos.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            servicos.RemoveAll<DbContextOptions<AppDbContext>>();
            servicos.AddDbContext<AppDbContext>(opcoes => opcoes.UseSqlite(_conexao));
        });
    }

    public HttpClient CriarNavegador() => CreateClient(new()
    {
        AllowAutoRedirect = false,
        BaseAddress = new Uri("https://localhost") // o cookie do login exige HTTPS
    });

    /// <summary>Faz o caminho real: o técnico cadastra o cliente e convida, e a pessoa cria a senha e entra.</summary>
    public async Task<HttpClient> CadastrarClienteAsync(string email)
    {
        var tecnico = await EntrarComoTecnicoAsync();
        var link = await ConvidarAsync(tecnico, await CriarClienteAsync(tecnico, $"Empresa de {email}"), email);
        await DefinirSenhaAsync(link);
        return await EntrarAsync(email);
    }

    /// <summary>Devolve o endereço da tela do cliente: /Clientes/Detalhes/{id}.</summary>
    public static async Task<string> CriarClienteAsync(HttpClient tecnico, string nome)
    {
        var resposta = await EnviarAsync(tecnico, "/Clientes/Novo", "/Clientes/Novo", new() { ["Nome"] = nome });
        return resposta.Headers.Location!.ToString();
    }

    public static async Task<string> ConvidarAsync(HttpClient tecnico, string cliente, string email)
    {
        await EnviarAsync(tecnico, cliente, cliente.Replace("Detalhes", "Convidar"),
            new() { ["Nome"] = "Pessoa de teste", ["Email"] = email });
        return LerLink(await tecnico.GetStringAsync(cliente));
    }

    public static string LerLink(string texto)
    {
        var link = Regex.Match(WebUtility.HtmlDecode(texto), @"/Conta/DefinirSenha\?[^\s""]+").Value;
        Assert.NotEmpty(link);
        return link;
    }

    public async Task<HttpResponseMessage> DefinirSenhaAsync(string link, string senha = Senha)
    {
        var partes = QueryHelpers.ParseQuery(link[link.IndexOf('?')..]);
        return await EnviarAsync(CriarNavegador(), link, "/Conta/DefinirSenha", new()
        {
            ["Conta"] = partes["conta"]!, ["Token"] = partes["token"]!,
            ["Senha"] = senha, ["ConfirmacaoSenha"] = senha
        });
    }

    public Task<HttpClient> EntrarComoTecnicoAsync() => EntrarAsync(EmailTecnico);

    public async Task<HttpClient> EntrarAsync(string email, string senha = Senha)
    {
        var navegador = CriarNavegador();
        var resposta = await TentarEntrarAsync(navegador, email, senha);
        Assert.Equal("/", resposta.Headers.Location?.ToString());
        return navegador;
    }

    public static Task<HttpResponseMessage> TentarEntrarAsync(HttpClient navegador, string email, string senha = Senha) =>
        EnviarAsync(navegador, "/Conta/Entrar", "/Conta/Entrar", new() { ["Email"] = email, ["Senha"] = senha });

    /// <summary>Abre uma página, pega o token do formulário e envia os campos, como um navegador faria.</summary>
    public static async Task<HttpResponseMessage> EnviarAsync(
        HttpClient navegador, string pagina, string destino, Dictionary<string, string> campos)
    {
        var html = await navegador.GetStringAsync(pagina);
        campos["__RequestVerificationToken"] =
            Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        return await navegador.PostAsync(destino, new FormUrlEncodedContent(campos));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _conexao.Dispose();
    }
}
