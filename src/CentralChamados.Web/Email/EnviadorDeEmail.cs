using System.Globalization;
using System.Text;
using System.Threading.Channels;
using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;
using CentralChamados.Web.Servicos;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace CentralChamados.Web.Email;

public record MensagemDeEmail(string Para, string Assunto, string Texto);

public interface IEnviadorDeEmail
{
    bool Configurado { get; }
    Task EnviarAsync(MensagemDeEmail mensagem, CancellationToken cancelamento = default);
}

/// <summary>Envia por SMTP. O servidor e a senha vêm da configuração Email:*, nunca do código.</summary>
public class EnviadorSmtp(IConfiguration configuracao) : IEnviadorDeEmail
{
    private readonly string _servidor = configuracao["Email:Servidor"] ?? "";

    public bool Configurado => !string.IsNullOrWhiteSpace(_servidor);

    public async Task EnviarAsync(MensagemDeEmail mensagem, CancellationToken cancelamento = default)
    {
        var email = new MimeMessage
        {
            Subject = mensagem.Assunto,
            Body = new TextPart("plain") { Text = mensagem.Texto }
        };
        email.From.Add(MailboxAddress.Parse(configuracao["Email:Remetente"] ?? ""));
        email.To.Add(MailboxAddress.Parse(mensagem.Para));

        using var smtp = new SmtpClient { Timeout = 15_000 };
        // Só o servidor de testes do Docker desliga a criptografia.
        var seguranca = configuracao.GetValue("Email:ExigirTls", true)
            ? SecureSocketOptions.StartTls
            : SecureSocketOptions.None;
        await smtp.ConnectAsync(_servidor, configuracao.GetValue("Email:Porta", 587), seguranca, cancelamento);
        if (configuracao["Email:Usuario"] is { Length: > 0 } usuario)
            await smtp.AuthenticateAsync(usuario, configuracao["Email:Senha"] ?? "", cancelamento);
        await smtp.SendAsync(email, cancelamento);
        await smtp.DisconnectAsync(true, cancelamento);
    }
}

/// <summary>
/// Envia em segundo plano. Na recuperação de senha, a tela responde no mesmo tempo
/// para e-mails com e sem conta, e ninguém descobre quem é cliente.
/// </summary>
public class FilaDeEmail(IEnviadorDeEmail enviador, ILogger<FilaDeEmail> log) : BackgroundService
{
    private readonly Channel<MensagemDeEmail> _fila = Channel.CreateBounded<MensagemDeEmail>(100);

    public void Adicionar(MensagemDeEmail mensagem) => _fila.Writer.TryWrite(mensagem);

    protected override async Task ExecuteAsync(CancellationToken parar)
    {
        await foreach (var mensagem in _fila.Reader.ReadAllAsync(parar))
        {
            try
            {
                await enviador.EnviarAsync(mensagem, parar);
            }
            catch (Exception erro) when (erro is not OperationCanceledException)
            {
                log.LogError(erro, "Falha ao enviar o e-mail \"{Assunto}\".", mensagem.Assunto); // sem o endereço da pessoa
            }
        }
    }
}

public static class Mensagens
{
    public static MensagemDeEmail Convite(Usuario usuario, string link) => new(usuario.Email!,
        "Crie sua senha na Central de Chamados",
        $"Olá, {usuario.NomeCompleto}.\n\nUse este link para criar sua senha. Ele vale por 24 horas:\n{link}\n\n"
        + "Se você não esperava este convite, ignore este e-mail.");

    public static MensagemDeEmail Recuperacao(Usuario usuario, string link) => new(usuario.Email!,
        "Troque sua senha da Central de Chamados",
        $"Olá, {usuario.NomeCompleto}.\n\nRecebemos um pedido para trocar sua senha. O link vale por 24 horas:\n{link}\n\n"
        + "Se não foi você, ignore este e-mail. Sua senha continua a mesma.");

    /// <summary>Leva só o título. O texto do chamado fica no sistema, protegido pelo login.</summary>
    public static MensagemDeEmail Aviso(string para, string nome, string oQueAconteceu, Chamado chamado, string link) => new(para,
        $"Chamado {chamado.Id}: {chamado.Titulo}",
        $"Olá, {nome}.\n\n{oQueAconteceu}: {chamado.Titulo}\n\nPara ver e responder:\n{link}");

    public static MensagemDeEmail RelatorioMensal(Mensal mensal, string empresa)
    {
        var mes = mensal.Mes.ToString("MMMM 'de' yyyy", CultureInfo.GetCultureInfo("pt-BR"));
        var texto = new StringBuilder($"Olá.\n\nEste é o relatório de atendimento de {mes} para {mensal.Cliente}.\n\n")
            .Append($"Chamados abertos: {mensal.Numeros.Abertos}\nChamados resolvidos: {mensal.Numeros.Concluidos}\n")
            .Append($"Tempo trabalhado: {mensal.Numeros.MinutosTrabalhados.EmHoras()}\n");

        foreach (var item in mensal.Atendimentos.Where(a => a.Resolvido))
            texto.Append($"\n#{item.Id} {item.Titulo}\nProblema: {item.Problema}\nSolução: {item.Solucao}\nTempo: {item.Minutos.EmHoras()}\n");
        if (mensal.Recomendacoes.Length > 0)
            texto.Append($"\nRecomendações\n{mensal.Recomendacoes}\n");

        return new(mensal.EmailDoCliente!, $"Relatório de atendimento de {mes}", texto.Append($"\n{empresa}").ToString());
    }
}
