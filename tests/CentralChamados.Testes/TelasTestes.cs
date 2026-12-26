using System.Net;

namespace CentralChamados.Testes;

/// <summary>Testes de ponta a ponta por HTTP: login, permissões e telas.</summary>
public class TelasTestes(AplicacaoDeTeste aplicacao) : IClassFixture<AplicacaoDeTeste>
{
    private static async Task<string> AbrirChamadoAsync(HttpClient cliente, string titulo)
    {
        var resposta = await AplicacaoDeTeste.EnviarAsync(cliente, "/Chamados/Novo", "/Chamados/Novo", new()
        {
            ["Titulo"] = titulo,
            ["Descricao"] = "Descrição",
            ["Prioridade"] = "Media"
        });
        Assert.Equal(HttpStatusCode.Redirect, resposta.StatusCode);
        return resposta.Headers.Location!.ToString(); // /Chamados/Detalhes/{id}
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Chamados/Novo")]
    [InlineData("/Chamados/Detalhes/1")]
    [InlineData("/Chamados/OrdemDeServico/1")]
    [InlineData("/Equipe")]
    [InlineData("/Clientes")]
    [InlineData("/Relatorios")]
    [InlineData("/Conta/TrocarSenha")]
    public async Task Sem_login_vai_para_a_tela_de_entrar(string endereco)
    {
        var resposta = await aplicacao.CriarNavegador().GetAsync(endereco);

        Assert.Equal(HttpStatusCode.Redirect, resposta.StatusCode);
        Assert.Contains("/Conta/Entrar", resposta.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("/api/chamados")]
    [InlineData("/api/chamados/1")]
    public async Task Api_sem_login_responde_401(string endereco)
    {
        var resposta = await aplicacao.CriarNavegador().GetAsync(endereco);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Senha_errada_nao_entra()
    {
        var resposta = await AplicacaoDeTeste.EnviarAsync(
            aplicacao.CriarNavegador(), "/Conta/Entrar", "/Conta/Entrar",
            new() { ["Email"] = AplicacaoDeTeste.EmailTecnico, ["Senha"] = "errada" });

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Contains("E-mail ou senha incorretos", await resposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Login_nao_redireciona_para_outro_site()
    {
        const string pagina = "/Conta/Entrar?returnUrl=https://site-malicioso.test";
        var resposta = await AplicacaoDeTeste.EnviarAsync(aplicacao.CriarNavegador(), pagina, pagina,
            new() { ["Email"] = AplicacaoDeTeste.EmailTecnico, ["Senha"] = AplicacaoDeTeste.Senha });

        Assert.Equal("/", resposta.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Cliente_nao_abre_chamado_de_outro_cliente()
    {
        var ana = await aplicacao.CadastrarClienteAsync("ana@exemplo.test");
        var bruno = await aplicacao.CadastrarClienteAsync("bruno@exemplo.test");
        var chamadoDaAna = await AbrirChamadoAsync(ana, "Chamado da Ana");

        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync(chamadoDaAna)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bruno.GetAsync(chamadoDaAna)).StatusCode);
    }

    [Fact]
    public async Task Cliente_nao_acessa_telas_do_tecnico_nem_assume_chamado()
    {
        var cliente = await aplicacao.CadastrarClienteAsync("carla@exemplo.test");
        var chamado = await AbrirChamadoAsync(cliente, "Chamado da Carla");
        var id = chamado.Split('/').Last();

        foreach (var pagina in new[] { "/Equipe", "/Clientes", "/Clientes/Detalhes/1" })
            Assert.Contains("/erro/403", (await cliente.GetAsync(pagina)).Headers.Location!.ToString());

        var assumir = await AplicacaoDeTeste.EnviarAsync(cliente, chamado, $"/Chamados/Assumir/{id}", new());

        Assert.Contains("/erro/403", assumir.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Formulario_sem_token_e_recusado()
    {
        var cliente = await aplicacao.CadastrarClienteAsync("davi@exemplo.test");

        var resposta = await cliente.PostAsync("/Chamados/Novo", new FormUrlEncodedContent([]));

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task Tecnico_atende_do_inicio_ate_a_ordem_de_servico()
    {
        var cliente = await aplicacao.CadastrarClienteAsync("elisa@exemplo.test");
        var chamado = await AbrirChamadoAsync(cliente, "Trocar a fonte");
        var id = chamado.Split('/').Last();
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();

        await AplicacaoDeTeste.EnviarAsync(tecnico, chamado, $"/Chamados/Assumir/{id}", new());
        await AplicacaoDeTeste.EnviarAsync(tecnico, chamado, $"/Chamados/Concluir/{id}",
            new() { ["Solucao"] = "Fonte nova instalada", ["Minutos"] = "40" });

        var ordem = await cliente.GetStringAsync($"/Chamados/OrdemDeServico/{id}");
        Assert.Contains("Fonte nova instalada", ordem);
        Assert.Contains("40 min", ordem);
    }

    [Fact]
    public async Task Arquivo_enviado_pela_tela_baixa_como_download()
    {
        var cliente = await aplicacao.CadastrarClienteAsync("arquivo@exemplo.test");
        var chamado = await AbrirChamadoAsync(cliente, "Com foto");
        var id = chamado.Split('/').Last();

        async Task EnviarArquivoAsync(string nome, byte[] conteudo)
        {
            var token = System.Text.RegularExpressions.Regex.Match(await cliente.GetStringAsync(chamado),
                "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
            await cliente.PostAsync($"/Chamados/Anexar/{id}", new MultipartFormDataContent
            {
                { new StringContent(token), "__RequestVerificationToken" },
                { new ByteArrayContent(conteudo), "arquivo", nome }
            });
        }

        await EnviarArquivoAsync("virus.exe", "MZ"u8.ToArray());
        Assert.Contains("Envie uma imagem JPG ou PNG, ou um PDF.", await cliente.GetStringAsync(chamado));

        await EnviarArquivoAsync("nota.pdf", "%PDF-1.7 teste"u8.ToArray());
        var html = await cliente.GetStringAsync(chamado);
        var endereco = System.Text.RegularExpressions.Regex.Match(html, @"/Chamados/\d+/Anexos/\d+").Value;

        var resposta = await cliente.GetAsync(endereco);
        Assert.Equal("attachment", resposta.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("nosniff", resposta.Headers.GetValues("X-Content-Type-Options").Single());
        var outro = await aplicacao.CadastrarClienteAsync("curioso@exemplo.test");
        Assert.Equal(HttpStatusCode.NotFound, (await outro.GetAsync(endereco)).StatusCode);
    }

    [Fact]
    public async Task Pergunta_resposta_reabertura_e_historico_aparecem_na_tela()
    {
        var cliente = await aplicacao.CadastrarClienteAsync("fluxo@exemplo.test");
        var chamado = await AbrirChamadoAsync(cliente, "Fluxo completo");
        var id = chamado.Split('/').Last();
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();
        Task Agir(HttpClient quem, string acao, params (string, string)[] campos) =>
            AplicacaoDeTeste.EnviarAsync(quem, chamado, $"/Chamados/{acao}/{id}", campos.ToDictionary());

        await Agir(tecnico, "Assumir");
        await Agir(tecnico, "Aguardar", ("Pergunta", "Qual o modelo?"));
        Assert.Contains("O técnico fez uma pergunta", await cliente.GetStringAsync(chamado));

        await Agir(cliente, "Comentar", ("Texto", "É o modelo X"));
        await Agir(tecnico, "Concluir", ("Solucao", "Peça trocada"), ("Minutos", "15"));
        await Agir(cliente, "Reabrir", ("Motivo", "Parou de novo"));

        var html = System.Net.WebUtility.HtmlDecode(await cliente.GetStringAsync(chamado));
        foreach (var trecho in new[] { "abriu o chamado", "assumiu o chamado", "respondeu ao técnico", "concluiu o chamado", "Motivo: Parou de novo" })
            Assert.Contains(trecho, html);
    }
}
