using System.Net;
using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;
using CentralChamados.Web.Servicos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CentralChamados.Testes;

/// <summary>Modo de demonstração e limite de envios.</summary>
public class DemonstracaoTestes
{
    private sealed class RelogioDeTeste : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private sealed class AplicacaoDeDemonstracao : AplicacaoDeTeste
    {
        public RelogioDeTeste Relogio { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Demonstracao:Ativa", "true");
        }
    }

    private sealed class AplicacaoComLimiteBaixo : AplicacaoDeTeste
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Limites:EnviosPorMinuto", "2");
        }
    }

    private static async Task<HttpClient> EntrarAsync(AplicacaoDeTeste aplicacao, bool tecnico)
    {
        var navegador = aplicacao.CriarNavegador();
        var resposta = await AplicacaoDeTeste.EnviarAsync(navegador, "/Conta/Entrar", "/Conta/EntrarNaDemonstracao",
            new() { ["tecnico"] = tecnico ? "true" : "false" });
        Assert.Equal("/", resposta.Headers.Location?.ToString());
        return navegador;
    }

    [Fact]
    public async Task Primeira_visita_ao_login_apaga_paginas_antigas_do_navegador()
    {
        await using var aplicacao = new AplicacaoDeDemonstracao();
        var navegador = aplicacao.CriarNavegador();

        var primeira = await navegador.GetAsync("/Conta/Entrar");
        var segunda = await navegador.GetAsync("/Conta/Entrar");

        Assert.Equal("\"cache\"", primeira.Headers.GetValues("Clear-Site-Data").Single());
        Assert.False(segunda.Headers.Contains("Clear-Site-Data"));
    }

    [Theory]
    [InlineData("Bruna Exemplo", "BE")]
    [InlineData("ana", "AN")]
    [InlineData("Maria de Souza", "MS")]
    public void Iniciais_usam_o_primeiro_e_o_ultimo_nome(string nome, string esperado) =>
        Assert.Equal(esperado, nome.Iniciais());

    [Fact]
    public async Task Visitante_entra_sem_senha_e_ve_os_dados_ficticios()
    {
        await using var aplicacao = new AplicacaoDeDemonstracao();

        var tecnico = await EntrarAsync(aplicacao, tecnico: true);
        var cliente = await EntrarAsync(aplicacao, tecnico: false);

        Assert.Contains("Impressora de etiquetas", await tecnico.GetStringAsync("/Chamados"));
        Assert.DoesNotContain("Impressora de etiquetas", await cliente.GetStringAsync("/Chamados"));
    }

    [Fact]
    public async Task Senhas_convites_e_tecnico_inicial_ficam_desligados_na_demonstracao()
    {
        await using var aplicacao = new AplicacaoDeDemonstracao();
        var tecnico = await EntrarAsync(aplicacao, tecnico: true);

        Assert.Equal(HttpStatusCode.NotFound, (await aplicacao.CriarNavegador().GetAsync("/Conta/EsqueciSenha")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await tecnico.GetAsync("/Conta/TrocarSenha")).StatusCode);

        await AplicacaoDeTeste.EnviarAsync(tecnico, "/Equipe", "/Equipe/Convidar",
            new() { ["Nome"] = "Intruso", ["Email"] = "intruso@exemplo.test" });
        var equipe = await tecnico.GetStringAsync("/Equipe");
        Assert.DoesNotContain("intruso@exemplo.test", equipe);
        Assert.DoesNotContain(AplicacaoDeTeste.EmailTecnico, equipe);
    }

    [Fact]
    public async Task O_que_o_visitante_escreveu_some_depois_de_uma_hora()
    {
        await using var original = new AplicacaoDeDemonstracao();
        var relogio = original.Relogio;
        await using var aplicacao = original.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<Demonstracao>();
            s.AddSingleton(p => ActivatorUtilities.CreateInstance<Demonstracao>(p, relogio));
        }));
        var demonstracao = aplicacao.Services.GetRequiredService<Demonstracao>();

        async Task<int> ContarDepoisDeEntrarAsync(bool escrever)
        {
            await using var escopo = aplicacao.Services.CreateAsyncScope();
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            var conta = await demonstracao.ObterContaAsync(tecnico: false, db);
            if (escrever)
            {
                db.Chamados.Add(new Chamado("Texto do visitante", "x", Prioridade.Baixa, conta.ClienteId!.Value, conta.Id, DateTime.UtcNow));
                db.Clientes.Add(new Cliente("Cliente do visitante", DateTime.UtcNow));
                await db.SaveChangesAsync();
            }
            Assert.Equal(db.Chamados.Any(c => c.Titulo == "Texto do visitante"), db.Clientes.Any(c => c.Nome == "Cliente do visitante"));
            return db.Chamados.Count(c => c.Titulo == "Texto do visitante");
        }

        Assert.Equal(1, await ContarDepoisDeEntrarAsync(escrever: true));
        relogio.Agora += TimeSpan.FromMinutes(59);
        Assert.Equal(1, await ContarDepoisDeEntrarAsync(escrever: false));
        relogio.Agora += TimeSpan.FromMinutes(1);
        Assert.Equal(0, await ContarDepoisDeEntrarAsync(escrever: false));
    }

    [Fact]
    public async Task Entra_com_a_senha_publica_e_encontra_varias_paginas()
    {
        await using var aplicacao = new AplicacaoDeDemonstracao();

        var tecnico = await aplicacao.EntrarAsync(Demonstracao.Emails.Tecnico, Demonstracao.Senha);
        var cliente = await aplicacao.EntrarAsync(Demonstracao.Emails.Cliente, Demonstracao.Senha);

        Assert.Contains("de 50</span>", await tecnico.GetStringAsync("/Chamados?Pagina=5"));
        Assert.Contains("rel=\"next\"", await cliente.GetStringAsync("/Chamados"));
        Assert.Contains("Atender primeiro", await tecnico.GetStringAsync("/"));
    }

    [Fact]
    public async Task Arquivo_do_visitante_e_trocado_pela_imagem_de_exemplo()
    {
        await using var aplicacao = new AplicacaoDeDemonstracao();
        await EntrarAsync(aplicacao, tecnico: true); // cria os dados
        await using var escopo = aplicacao.Services.CreateAsyncScope();
        var servico = escopo.ServiceProvider.GetRequiredService<ChamadoService>();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var visitante = new UsuarioAtual(db.Users.Single(u => u.Email == Demonstracao.Emails.Tecnico).Id, EhTecnico: true);
        var id = db.Chamados.First(c => c.Status == StatusChamado.Aberto && c.Anexos.Count == 0).Id;

        await servico.AnexarAsync(id, visitante, "segredo.pdf", "%PDF-1.7 texto do visitante"u8.ToArray());

        var anexo = Assert.Single((await servico.ObterAsync(id, visitante))!.Anexos);
        var arquivo = await servico.BaixarAnexoAsync(id, anexo.Id, visitante);
        Assert.Equal("arquivo-de-exemplo.png", arquivo!.Nome);
        Assert.Equal(DadosFicticios.ImagemDeExemplo, arquivo.Conteudo);
    }

    [Fact]
    public async Task Visitante_nao_estraga_os_clientes_da_demonstracao()
    {
        await using var aplicacao = new AplicacaoDeDemonstracao();
        var tecnico = await EntrarAsync(aplicacao, tecnico: true);

        foreach (var acao in new[] { "Desativar", "Anonimizar", "Excluir" })
            await AplicacaoDeTeste.EnviarAsync(tecnico, "/Clientes/Detalhes/1", $"/Clientes/{acao}/1", new());

        await using var escopo = aplicacao.Services.CreateAsyncScope();
        var cliente = await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Clientes.FindAsync(1);
        Assert.Equal(("Padaria Exemplo", true), (cliente!.Nome, cliente.Ativo));
    }

    [Fact]
    public async Task Demonstracao_nao_liga_em_banco_com_contas_reais()
    {
        await using var aplicacao = new AplicacaoDeDemonstracao();
        await using var escopo = aplicacao.Services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.Add(new Usuario { UserName = "real", Email = "pessoa@exemplo.test" });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            aplicacao.Services.GetRequiredService<Demonstracao>().PrepararAsync(escopo.ServiceProvider));
    }

    [Fact]
    public async Task Fora_da_demonstracao_o_login_sem_senha_nao_existe()
    {
        await using var aplicacao = new AplicacaoDeTeste();

        var tela = await AplicacaoDeTeste.EnviarAsync(aplicacao.CriarNavegador(),
            "/Conta/Entrar", "/Conta/EntrarNaDemonstracao", new() { ["tecnico"] = "true" });
        var api = await aplicacao.CriarNavegador().PostAsync("/api/entrar-na-demonstracao", null);

        Assert.Equal(HttpStatusCode.NotFound, tela.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, api.StatusCode);
    }

    [Fact]
    public async Task Muitos_envios_seguidos_respondem_429()
    {
        await using var aplicacao = new AplicacaoComLimiteBaixo();
        var navegador = aplicacao.CriarNavegador();

        await navegador.PostAsync("/api/entrar", null);
        await navegador.PostAsync("/api/entrar", null);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await navegador.PostAsync("/api/entrar", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await navegador.GetAsync("/Conta/Entrar")).StatusCode);
    }
}
