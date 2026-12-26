using System.Collections.Concurrent;
using System.Net;
using CentralChamados.Web.Dados;
using CentralChamados.Web.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CentralChamados.Testes;

/// <summary>Cadastro de clientes, convites, senhas e exclusão de dados.</summary>
public class ClientesTestes(AplicacaoDeTeste aplicacao) : IClassFixture<AplicacaoDeTeste>
{
    /// <summary>Guarda os e-mails na memória em vez de enviar.</summary>
    private sealed class CaixaDeEmail : IEnviadorDeEmail
    {
        public ConcurrentQueue<MensagemDeEmail> Mensagens { get; } = new();
        public bool Configurado => true;

        public Task EnviarAsync(MensagemDeEmail mensagem, CancellationToken cancelamento = default)
        {
            Mensagens.Enqueue(mensagem);
            return Task.CompletedTask;
        }
    }

    private sealed class AplicacaoComEmail : AplicacaoDeTeste
    {
        public CaixaDeEmail Caixa { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Site:Endereco", "https://central.exemplo.test");
            builder.ConfigureServices(servicos =>
            {
                servicos.RemoveAll<IEnviadorDeEmail>();
                servicos.AddSingleton<IEnviadorDeEmail>(Caixa);
            });
        }
    }

    private static Task<HttpResponseMessage> AgirAsync(HttpClient tecnico, string cliente, string acao) =>
        AplicacaoDeTeste.EnviarAsync(tecnico, cliente, cliente.Replace("Detalhes", acao), new());

    [Fact]
    public async Task Cadastra_edita_busca_e_exclui()
    {
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();
        var cliente = await AplicacaoDeTeste.CriarClienteAsync(tecnico, "Oficina Um");

        var edicao = cliente.Replace("Detalhes", "Editar");
        await AplicacaoDeTeste.EnviarAsync(tecnico, edicao, edicao,
            new() { ["Nome"] = "Oficina Dois", ["Telefone"] = "(16) 5555-0199" });
        Assert.Contains("(16) 5555-0199", await tecnico.GetStringAsync(cliente));
        Assert.Contains("Oficina Dois", await tecnico.GetStringAsync("/Clientes?busca=Oficina"));

        await AgirAsync(tecnico, cliente, "Excluir");
        Assert.Equal(HttpStatusCode.NotFound, (await tecnico.GetAsync(cliente)).StatusCode);
    }

    [Fact]
    public async Task Cadastro_sem_nome_mostra_o_erro()
    {
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();

        var resposta = await AplicacaoDeTeste.EnviarAsync(tecnico, "/Clientes/Novo", "/Clientes/Novo", new() { ["Nome"] = "" });

        Assert.Contains("Informe o nome.", await resposta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Lista_de_clientes_tem_paginas()
    {
        await using var nova = new AplicacaoDeTeste();
        var tecnico = await nova.EntrarComoTecnicoAsync();
        for (var i = 1; i <= 16; i++)
            await AplicacaoDeTeste.CriarClienteAsync(tecnico, $"Cliente {i:00}");

        Assert.DoesNotContain("Cliente 16", await tecnico.GetStringAsync("/Clientes"));
        Assert.Contains("Cliente 16", await tecnico.GetStringAsync("/Clientes?pagina=2"));
    }

    [Fact]
    public async Task Link_do_convite_so_vale_uma_vez()
    {
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();
        var cliente = await AplicacaoDeTeste.CriarClienteAsync(tecnico, "Convite");
        var link = await AplicacaoDeTeste.ConvidarAsync(tecnico, cliente, "convite@exemplo.test");

        Assert.Equal(HttpStatusCode.Redirect, (await aplicacao.DefinirSenhaAsync(link)).StatusCode);

        var segunda = await aplicacao.DefinirSenhaAsync(link, "senha-de-outra-pessoa");
        Assert.Contains("venceu ou já foi usado", WebUtility.HtmlDecode(await segunda.Content.ReadAsStringAsync()));
        await aplicacao.EntrarAsync("convite@exemplo.test");
    }

    [Fact]
    public async Task Pessoas_da_mesma_empresa_veem_os_mesmos_chamados()
    {
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();
        var empresa = await AplicacaoDeTeste.CriarClienteAsync(tecnico, "Empresa com duas pessoas");
        foreach (var email in new[] { "um@exemplo.test", "dois@exemplo.test" })
            await aplicacao.DefinirSenhaAsync(await AplicacaoDeTeste.ConvidarAsync(tecnico, empresa, email));

        await AplicacaoDeTeste.EnviarAsync(await aplicacao.EntrarAsync("um@exemplo.test"), "/Chamados/Novo", "/Chamados/Novo",
            new() { ["Titulo"] = "Chamado compartilhado", ["Descricao"] = "x", ["Prioridade"] = "Media" });

        Assert.Contains("Chamado compartilhado", await (await aplicacao.EntrarAsync("dois@exemplo.test")).GetStringAsync("/Chamados"));
    }

    [Fact]
    public async Task Cliente_desativado_nao_entra_e_volta_quando_ativado()
    {
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();
        var cliente = await AplicacaoDeTeste.CriarClienteAsync(tecnico, "Pausado");
        await aplicacao.DefinirSenhaAsync(await AplicacaoDeTeste.ConvidarAsync(tecnico, cliente, "pausado@exemplo.test"));

        await AgirAsync(tecnico, cliente, "Desativar");
        var bloqueado = await AplicacaoDeTeste.TentarEntrarAsync(aplicacao.CriarNavegador(), "pausado@exemplo.test");
        Assert.Contains("E-mail ou senha incorretos", await bloqueado.Content.ReadAsStringAsync());

        await AgirAsync(tecnico, cliente, "Ativar");
        await aplicacao.EntrarAsync("pausado@exemplo.test");
    }

    [Fact]
    public async Task Apagar_dados_pessoais_guarda_o_chamado_e_remove_a_pessoa()
    {
        var pessoa = await aplicacao.CadastrarClienteAsync("maria@exemplo.test");
        await AplicacaoDeTeste.EnviarAsync(pessoa, "/Chamados/Novo", "/Chamados/Novo",
            new() { ["Titulo"] = "Histórico", ["Descricao"] = "x", ["Prioridade"] = "Media" });

        await using var escopo = aplicacao.Services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var chamado = await db.Chamados.AsNoTracking().SingleAsync(c => c.Titulo == "Histórico");
        var cliente = $"/Clientes/Detalhes/{chamado.ClienteId}";
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();

        // Com chamado em aberto, não apaga. Com histórico, não exclui.
        await AgirAsync(tecnico, cliente, "Anonimizar");
        await AgirAsync(tecnico, cliente, "Excluir");
        Assert.Contains("maria@exemplo.test", await tecnico.GetStringAsync(cliente));

        await AplicacaoDeTeste.EnviarAsync(pessoa, $"/Chamados/Detalhes/{chamado.Id}", $"/Chamados/Cancelar/{chamado.Id}", new());
        await AgirAsync(tecnico, cliente, "Anonimizar");

        Assert.False(await db.Users.AnyAsync(u => u.Email!.Contains("maria") || u.UserName!.Contains("maria")
            || u.NormalizedEmail!.Contains("MARIA") || u.NormalizedUserName!.Contains("MARIA")));
        Assert.False(await db.Clientes.AnyAsync(c => c.Nome.Contains("maria")));
        Assert.True(await db.Chamados.AnyAsync(c => c.Id == chamado.Id));
    }

    [Fact]
    public async Task Tecnico_removido_nao_entra_mais()
    {
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();
        await AplicacaoDeTeste.EnviarAsync(tecnico, "/Equipe", "/Equipe/Convidar",
            new() { ["Nome"] = "Novo técnico", ["Email"] = "novo-tecnico@exemplo.test" });
        await aplicacao.DefinirSenhaAsync(AplicacaoDeTeste.LerLink(await tecnico.GetStringAsync("/Equipe")));
        var novo = await aplicacao.EntrarAsync("novo-tecnico@exemplo.test");
        Assert.Equal(HttpStatusCode.OK, (await novo.GetAsync("/Clientes")).StatusCode);

        await using var escopo = aplicacao.Services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = (await db.Users.AsNoTracking().SingleAsync(u => u.Email == "novo-tecnico@exemplo.test")).Id;
        await AplicacaoDeTeste.EnviarAsync(tecnico, "/Equipe", "/Equipe/Remover", new() { ["usuarioId"] = id });

        var tentativa = await AplicacaoDeTeste.TentarEntrarAsync(aplicacao.CriarNavegador(), "novo-tecnico@exemplo.test");
        Assert.Equal(HttpStatusCode.OK, tentativa.StatusCode);
    }

    [Fact]
    public async Task Troca_a_propria_senha()
    {
        var pessoa = await aplicacao.CadastrarClienteAsync("troca@exemplo.test");
        async Task<HttpResponseMessage> TrocarAsync(string atual) =>
            await AplicacaoDeTeste.EnviarAsync(pessoa, "/Conta/TrocarSenha", "/Conta/TrocarSenha",
                new() { ["SenhaAtual"] = atual, ["Senha"] = "uma-senha-nova", ["ConfirmacaoSenha"] = "uma-senha-nova" });

        Assert.Contains("A senha atual está incorreta", WebUtility.HtmlDecode(await (await TrocarAsync("errada")).Content.ReadAsStringAsync()));
        Assert.Equal(HttpStatusCode.Redirect, (await TrocarAsync(AplicacaoDeTeste.Senha)).StatusCode);
        await aplicacao.EntrarAsync("troca@exemplo.test", "uma-senha-nova");
    }

    [Fact]
    public async Task Convite_por_email_confirma_o_endereco_e_permite_recuperar_a_senha()
    {
        await using var comEmail = new AplicacaoComEmail();
        var tecnico = await comEmail.EntrarComoTecnicoAsync();
        var cliente = await AplicacaoDeTeste.CriarClienteAsync(tecnico, "Com e-mail");
        await AplicacaoDeTeste.EnviarAsync(tecnico, cliente, cliente.Replace("Detalhes", "Convidar"),
            new() { ["Nome"] = "Pessoa", ["Email"] = "pessoa@exemplo.test" });

        // O link vai só por e-mail, com o endereço configurado, e não aparece na tela do técnico.
        Assert.DoesNotContain("DefinirSenha", await tecnico.GetStringAsync(cliente));
        Assert.True(comEmail.Caixa.Mensagens.TryDequeue(out var convite));
        Assert.Contains("https://central.exemplo.test/Conta/DefinirSenha", convite.Texto);

        // Antes de confirmar o endereço, a recuperação não envia nada.
        Task PedirAsync(string email) => AplicacaoDeTeste.EnviarAsync(comEmail.CriarNavegador(),
            "/Conta/EsqueciSenha", "/Conta/EsqueciSenha", new() { ["Email"] = email });
        await PedirAsync("pessoa@exemplo.test");
        await PedirAsync("ninguem@exemplo.test");

        await comEmail.DefinirSenhaAsync(AplicacaoDeTeste.LerLink(convite.Texto));
        await PedirAsync("pessoa@exemplo.test");

        MensagemDeEmail? recuperacao;
        for (var i = 0; !comEmail.Caixa.Mensagens.TryDequeue(out recuperacao) && i < 100; i++)
            await Task.Delay(50); // a fila envia em segundo plano
        Assert.Equal("Troque sua senha da Central de Chamados", recuperacao?.Assunto);
        Assert.Empty(comEmail.Caixa.Mensagens);

        await comEmail.DefinirSenhaAsync(AplicacaoDeTeste.LerLink(recuperacao!.Texto), "senha-recuperada");
        await comEmail.EntrarAsync("pessoa@exemplo.test", "senha-recuperada");
    }

    [Fact]
    public async Task Aviso_de_privacidade_abre_sem_login()
    {
        Assert.Contains("LGPD", await aplicacao.CriarNavegador().GetStringAsync("/Privacidade"));
    }
}
