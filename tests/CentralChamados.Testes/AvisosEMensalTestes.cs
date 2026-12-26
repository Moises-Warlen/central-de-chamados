using System.Net;
using CentralChamados.Web.Dados;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CentralChamados.Testes;

/// <summary>Sino, e-mails e relatório mensal, pelo mesmo caminho que o navegador faz.</summary>
public class AvisosEMensalTestes
{
    private sealed class EmailFalso : IEnviadorDeEmail
    {
        public List<MensagemDeEmail> Enviados { get; } = [];
        public bool Configurado => true;

        public Task EnviarAsync(MensagemDeEmail mensagem, CancellationToken cancelamento = default)
        {
            lock (Enviados)
                Enviados.Add(mensagem);
            return Task.CompletedTask;
        }
    }

    private sealed class AplicacaoComEmail : AplicacaoDeTeste
    {
        public EmailFalso Email { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Site:Endereco", "https://site.test");
            builder.ConfigureServices(s =>
            {
                s.RemoveAll<IEnviadorDeEmail>();
                s.AddSingleton<IEnviadorDeEmail>(Email);
            });
        }
    }

    private static async Task<string> AbrirChamadoAsync(HttpClient cliente, string titulo)
    {
        var resposta = await AplicacaoDeTeste.EnviarAsync(cliente, "/Chamados/Novo", "/Chamados/Novo",
            new() { ["Titulo"] = titulo, ["Descricao"] = "problema descrito", ["Prioridade"] = "Media", ["Tipo"] = "Rede" });
        return resposta.Headers.Location!.ToString();
    }

    private static Task<HttpResponseMessage> AgirAsync(
        HttpClient pessoa, string chamado, string acao, Dictionary<string, string>? campos = null) =>
        AplicacaoDeTeste.EnviarAsync(pessoa, chamado, chamado.Replace("Detalhes", acao), campos ?? []);

    private static async Task<int> NaoLidosAsync(HttpClient pessoa)
    {
        var html = await pessoa.GetStringAsync("/Avisos/Sino");
        return int.Parse(html.Split("data-nao-lidos=\"")[1].Split('"')[0]);
    }

    [Fact]
    public async Task Sino_avisa_chamado_novo_e_resposta_so_para_quem_interessa()
    {
        await using var aplicacao = new AplicacaoDeTeste();
        var ana = await aplicacao.CadastrarClienteAsync("ana@exemplo.test");
        var bruno = await aplicacao.CadastrarClienteAsync("bruno@exemplo.test");
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();

        var chamado = await AbrirChamadoAsync(ana, "Sem internet no caixa");
        Assert.Equal((1, 0, 0), (await NaoLidosAsync(tecnico), await NaoLidosAsync(ana), await NaoLidosAsync(bruno)));
        Assert.Contains("Sem internet no caixa", await tecnico.GetStringAsync("/Avisos"));

        await tecnico.GetAsync(chamado); // abrir o chamado marca como lido
        Assert.Equal(0, await NaoLidosAsync(tecnico));

        await AgirAsync(tecnico, chamado, "Assumir");
        await AgirAsync(tecnico, chamado, "Comentar", new() { ["Texto"] = "Já vou aí." });
        Assert.Equal((0, 2, 0), (await NaoLidosAsync(tecnico), await NaoLidosAsync(ana), await NaoLidosAsync(bruno)));

        await AplicacaoDeTeste.EnviarAsync(ana, "/Avisos", "/Avisos/MarcarComoLidos", []);
        Assert.Equal(0, await NaoLidosAsync(ana));
    }

    [Fact]
    public async Task Email_avisa_sem_levar_o_texto_do_chamado()
    {
        await using var aplicacao = new AplicacaoComEmail();
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();
        var empresa = await AplicacaoDeTeste.CriarClienteAsync(tecnico, "Padaria");
        await AplicacaoDeTeste.EnviarAsync(tecnico, empresa, empresa.Replace("Detalhes", "Convidar"),
            new() { ["Nome"] = "Ana", ["Email"] = "ana@exemplo.test" });
        await aplicacao.DefinirSenhaAsync(AplicacaoDeTeste.LerLink(aplicacao.Email.Enviados.Single().Texto));
        var ana = await aplicacao.EntrarAsync("ana@exemplo.test");

        var chamado = await AbrirChamadoAsync(ana, "Sem internet no caixa");

        MensagemDeEmail? aviso = null;
        for (var i = 0; i < 50 && aviso is null; i++) // o envio é em segundo plano
        {
            await Task.Delay(50);
            lock (aplicacao.Email.Enviados)
                aviso = aplicacao.Email.Enviados.SingleOrDefault(e => e.Para == AplicacaoDeTeste.EmailTecnico);
        }
        Assert.NotNull(aviso);
        Assert.Contains("Sem internet no caixa", aviso.Assunto);
        Assert.Contains("https://site.test" + chamado, aviso.Texto);
        Assert.DoesNotContain("problema descrito", aviso.Texto);
    }

    [Fact]
    public async Task Relatorio_mensal_mostra_problema_solucao_e_tempo_e_respeita_o_rascunho()
    {
        await using var aplicacao = new AplicacaoDeTeste();
        var ana = await aplicacao.CadastrarClienteAsync("ana@exemplo.test");
        var bruno = await aplicacao.CadastrarClienteAsync("bruno@exemplo.test");
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();
        var chamado = await AbrirChamadoAsync(ana, "Sem internet no caixa");
        await AgirAsync(tecnico, chamado, "Assumir");
        await AgirAsync(tecnico, chamado, "Concluir", new() { ["Solucao"] = "Cabo trocado", ["Minutos"] = "95" });

        int idDaAna;
        await using (var escopo = aplicacao.Services.CreateAsyncScope())
            idDaAna = escopo.ServiceProvider.GetRequiredService<AppDbContext>().Chamados.Single().ClienteId;
        var mes = DateTime.UtcNow.AddHours(-3).ToString("yyyy-MM");
        var endereco = $"/Relatorios/Mensal?clienteId={idDaAna}&mes={mes}";

        async Task<string> LerAsync(HttpClient pessoa) => WebUtility.HtmlDecode(await pessoa.GetStringAsync(endereco));
        Task<HttpResponseMessage> EscreverAsync(HttpClient pessoa, string acao) => AplicacaoDeTeste.EnviarAsync(
            pessoa, "/Privacidade", $"/Relatorios/{acao}",
            new() { ["ClienteId"] = idDaAna.ToString(), ["Mes"] = $"{mes}-01", ["Recomendacoes"] = "Trocar o nobreak" });

        await EscreverAsync(tecnico, "SalvarMensal");
        foreach (var texto in new[] { "Sem internet no caixa", "problema descrito", "Cabo trocado", "1h35", "NexaCore TI", "Trocar o nobreak" })
            Assert.Contains(texto, await LerAsync(tecnico));

        var daAna = await LerAsync(ana);
        Assert.Contains("Cabo trocado", daAna);
        Assert.DoesNotContain("Trocar o nobreak", daAna); // ainda é rascunho
        Assert.DoesNotContain("name=\"Recomendacoes\"", daAna);

        // Bruno troca o número no endereço e continua vendo só a empresa dele.
        var doBruno = await LerAsync(bruno);
        Assert.Contains("Empresa de bruno@exemplo.test", doBruno);
        Assert.DoesNotContain("Cabo trocado", doBruno);
        foreach (var pagina in new[] { "/Relatorios", "/Relatorios/Exportar" })
            Assert.DoesNotContain("ana@exemplo.test", await bruno.GetStringAsync($"{pagina}?clienteId={idDaAna}"));
        Assert.DoesNotContain("Técnicos que mais resolveram", WebUtility.HtmlDecode(await bruno.GetStringAsync("/Relatorios")));
        Assert.Contains("/erro/403", (await EscreverAsync(bruno, "LiberarMensal")).Headers.Location!.ToString());

        await EscreverAsync(tecnico, "LiberarMensal");
        Assert.Contains("Trocar o nobreak", await LerAsync(ana));
        Assert.DoesNotContain("Trocar o nobreak", await LerAsync(bruno));
    }

    [Fact]
    public async Task Relatorio_mensal_vai_por_email_para_o_cliente()
    {
        await using var aplicacao = new AplicacaoComEmail();
        var tecnico = await aplicacao.EntrarComoTecnicoAsync();
        await AplicacaoDeTeste.EnviarAsync(tecnico, "/Clientes/Novo", "/Clientes/Novo",
            new() { ["Nome"] = "Padaria", ["Email"] = "contato@padaria.test" });
        int id;
        await using (var escopo = aplicacao.Services.CreateAsyncScope())
        {
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            id = db.Clientes.Single().Id;
            var tecnicoId = db.Users.Single().Id;
            var chamado = new Chamado("Lento", "Demora a ligar", Prioridade.Media, id, tecnicoId, new(2026, 3, 5, 12, 0, 0, DateTimeKind.Utc));
            chamado.Assumir(tecnicoId, chamado.AbertoEm);
            chamado.Concluir(tecnicoId, "SSD novo", 90, chamado.AbertoEm.AddHours(5));
            db.Chamados.Add(chamado);
            await db.SaveChangesAsync();
        }

        await AplicacaoDeTeste.EnviarAsync(tecnico, $"/Relatorios/Mensal?clienteId={id}&mes=2026-03", "/Relatorios/LiberarMensal",
            new() { ["ClienteId"] = id.ToString(), ["Mes"] = "2026-03-01", ["Recomendacoes"] = "Limpeza anual" });

        var email = aplicacao.Email.Enviados.Single(e => e.Para == "contato@padaria.test");
        Assert.Contains("março de 2026", email.Assunto);
        foreach (var texto in new[] { "Demora a ligar", "SSD novo", "1h30", "Limpeza anual" })
            Assert.Contains(texto, email.Texto);
    }
}
