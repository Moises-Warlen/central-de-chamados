using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace CentralChamados.Testes;

/// <summary>API REST com token, do login até a conclusão.</summary>
public class ApiTestes(AplicacaoDeTeste aplicacao) : IClassFixture<AplicacaoDeTeste>
{
    private async Task<HttpClient> EntrarNaApiAsync(string email)
    {
        var api = aplicacao.CriarNavegador();
        var resposta = await api.PostAsJsonAsync("/api/entrar", new { email, senha = AplicacaoDeTeste.Senha });
        resposta.EnsureSuccessStatusCode();
        var token = (await resposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return api;
    }

    private async Task<HttpClient> NovoClienteAsync(string email)
    {
        await aplicacao.CadastrarClienteAsync(email);
        return await EntrarNaApiAsync(email);
    }

    private static async Task<string> AbrirAsync(HttpClient api)
    {
        var resposta = await api.PostAsJsonAsync("/api/chamados",
            new { titulo = "Sem rede", descricao = "Parou agora", prioridade = "Alta" });
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        return resposta.Headers.Location!.AbsolutePath; // /api/chamados/{id}
    }

    [Fact]
    public async Task Senha_errada_responde_401()
    {
        var resposta = await aplicacao.CriarNavegador().PostAsJsonAsync("/api/entrar",
            new { email = AplicacaoDeTeste.EmailTecnico, senha = "errada" });

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Atendimento_completo_pela_api()
    {
        var cliente = await NovoClienteAsync("api1@exemplo.test");
        var tecnico = await EntrarNaApiAsync(AplicacaoDeTeste.EmailTecnico);
        var chamado = await AbrirAsync(cliente);

        Assert.Equal(HttpStatusCode.NoContent, (await tecnico.PostAsync($"{chamado}/assumir", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await tecnico.PostAsJsonAsync($"{chamado}/comentarios", new { texto = "A caminho" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await tecnico.PostAsJsonAsync($"{chamado}/concluir", new { solucao = "Cabo trocado", minutos = 20 })).StatusCode);

        var final = await cliente.GetFromJsonAsync<JsonElement>(chamado);
        Assert.Equal("Concluido", final.GetProperty("status").GetString());
        Assert.Equal("Cabo trocado", final.GetProperty("solucao").GetString());
    }

    [Fact]
    public async Task Regra_violada_responde_409()
    {
        var cliente = await NovoClienteAsync("api2@exemplo.test");
        var tecnico = await EntrarNaApiAsync(AplicacaoDeTeste.EmailTecnico);
        var chamado = await AbrirAsync(cliente);
        await tecnico.PostAsync($"{chamado}/assumir", null);

        Assert.Equal(HttpStatusCode.Conflict, (await tecnico.PostAsync($"{chamado}/assumir", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await cliente.PostAsync($"{chamado}/cancelar", null)).StatusCode);
    }

    [Fact]
    public async Task Cliente_nao_assume_nem_ve_chamado_de_outro()
    {
        var ana = await NovoClienteAsync("api3@exemplo.test");
        var bruno = await NovoClienteAsync("api4@exemplo.test");
        var chamado = await AbrirAsync(ana);

        Assert.Equal(HttpStatusCode.Forbidden, (await ana.PostAsync($"{chamado}/assumir", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bruno.GetAsync(chamado)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bruno.PostAsync($"{chamado}/cancelar", null)).StatusCode);
    }

    [Fact]
    public async Task Dados_invalidos_respondem_400()
    {
        var cliente = await NovoClienteAsync("api5@exemplo.test");

        var resposta = await cliente.PostAsJsonAsync("/api/chamados", new { titulo = "", descricao = "" });

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task Cookie_das_telas_nao_vale_na_api()
    {
        var navegador = await aplicacao.CadastrarClienteAsync("api6@exemplo.test");

        Assert.Equal(HttpStatusCode.Unauthorized, (await navegador.GetAsync("/api/chamados")).StatusCode);
    }

    [Fact]
    public async Task Cadastro_de_clientes_pela_api()
    {
        var tecnico = await EntrarNaApiAsync(AplicacaoDeTeste.EmailTecnico);

        var criado = await tecnico.PostAsJsonAsync("/api/clientes", new { nome = "Mercado API", telefone = "123" });
        var endereco = criado.Headers.Location!.AbsolutePath;
        Assert.Equal(HttpStatusCode.NoContent, (await tecnico.PutAsJsonAsync(endereco, new { nome = "Mercado Novo" })).StatusCode);
        Assert.Contains("Mercado Novo", await tecnico.GetStringAsync("/api/clientes?busca=Mercado"));

        Assert.Equal(HttpStatusCode.NoContent, (await tecnico.DeleteAsync(endereco)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tecnico.GetAsync(endereco)).StatusCode);
    }

    [Fact]
    public async Task Cliente_nao_ve_o_cadastro_de_clientes_na_api()
    {
        var cliente = await NovoClienteAsync("api7@exemplo.test");

        Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync("/api/clientes")).StatusCode);
    }

    [Fact]
    public async Task Token_para_de_valer_quando_o_cliente_e_desativado()
    {
        var cliente = await NovoClienteAsync("api8@exemplo.test");
        var telas = await aplicacao.EntrarComoTecnicoAsync();
        var html = await telas.GetStringAsync("/Clientes?busca=api8");
        var id = System.Text.RegularExpressions.Regex.Match(html, @"/Clientes/Detalhes/(\d+)").Groups[1].Value;
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/chamados")).StatusCode);

        await AplicacaoDeTeste.EnviarAsync(telas, $"/Clientes/Detalhes/{id}", $"/Clientes/Desativar/{id}", new());

        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/chamados")).StatusCode);
    }
}
