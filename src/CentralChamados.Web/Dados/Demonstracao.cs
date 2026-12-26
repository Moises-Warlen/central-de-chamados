using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CentralChamados.Web.Dados;

/// <summary>
/// Modo de demonstração pública, ligado pela configuração Demonstracao:Ativa.
/// O visitante entra com um clique, e os dados fictícios voltam ao início de hora em hora.
/// </summary>
public class Demonstracao(IConfiguration configuracao, TimeProvider relogio)
{
    private const string Dominio = "@demo.example";
    private const string EmailCliente = "cliente" + Dominio;
    private const string EmailOutroCliente = "clinica" + Dominio;
    private const string EmailTecnico = "tecnico" + Dominio;
    private const string EmailBruna = "bruna" + Dominio;
    private const string EmailRafael = "rafael" + Dominio;

    /// <summary>Senha pública, mostrada na tela de login da demonstração. Não protege nada.</summary>
    public const string Senha = "demonstracao";
    public static readonly (string Tecnico, string Cliente) Emails = (EmailTecnico, EmailCliente);

    private static readonly TimeSpan Intervalo = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _umPorVez = new(1);
    private DateTimeOffset? _ultimaRestauracao;

    public bool Ativa { get; } = configuracao.GetValue<bool>("Demonstracao:Ativa");

    /// <summary>Cria as contas fictícias, com a senha pública da demonstração.</summary>
    public async Task PrepararAsync(IServiceProvider servicos)
    {
        // Restaurar apaga todos os chamados. Por isso, o modo não liga em um banco com contas de verdade.
        var db = servicos.GetRequiredService<AppDbContext>();
        if (await db.Users.AnyAsync(u => !u.Email!.EndsWith(Dominio)))
            throw new InvalidOperationException("O banco tem contas reais. Use um banco separado para a demonstração.");

        var usuarios = servicos.GetRequiredService<UserManager<Usuario>>();
        await CriarContaAsync(usuarios, EmailCliente, "Padaria Exemplo", Perfis.Cliente);
        await CriarContaAsync(usuarios, EmailOutroCliente, "Clínica Exemplo", Perfis.Cliente);
        await CriarContaAsync(usuarios, EmailTecnico, "Técnico Exemplo", Perfis.Tecnico);
        await CriarContaAsync(usuarios, EmailBruna, "Bruna Exemplo", Perfis.Tecnico);
        await CriarContaAsync(usuarios, EmailRafael, "Rafael Exemplo", Perfis.Tecnico);
    }

    /// <summary>Restaura os dados, se já passou uma hora, e devolve a conta do perfil escolhido.</summary>
    public async Task<Usuario> ObterContaAsync(bool tecnico, AppDbContext db)
    {
        await RestaurarSeVenceuAsync(db);
        var email = tecnico ? EmailTecnico : EmailCliente;
        return await db.Users.SingleAsync(u => u.Email == email);
    }

    public async Task RestaurarSeVenceuAsync(AppDbContext db)
    {
        if (!Ativa)
            return;

        await _umPorVez.WaitAsync();
        try
        {
            var agora = relogio.GetUtcNow();
            if (_ultimaRestauracao is null || agora - _ultimaRestauracao >= Intervalo)
            {
                await RestaurarAsync(db, agora.UtcDateTime);
                _ultimaRestauracao = agora;
            }
        }
        finally
        {
            _umPorVez.Release();
        }
    }

    private static async Task RestaurarAsync(AppDbContext db, DateTime agora)
    {
        await db.Chamados.ExecuteDeleteAsync(); // comentários, arquivos e histórico são apagados junto
        await db.RelatoriosMensais.ExecuteDeleteAsync();
        await db.Clientes.Where(c => !db.Users.Any(u => u.ClienteId == c.Id)).ExecuteDeleteAsync();

        var contas = await db.Users.Include(u => u.Cliente).ToDictionaryAsync(u => u.Email!);
        var (padaria, clinica) = (contas[EmailCliente], contas[EmailOutroCliente]);
        padaria.Cliente!.Editar("Padaria Exemplo", "contato@padaria.example", "(16) 5555-0101", "Rua das Flores, 100", null);
        clinica.Cliente!.Editar("Clínica Exemplo", "contato@clinica.example", "(16) 5555-0102", "Av. Central, 200", null);

        var outros = DadosFicticios.OutrosClientes.Select(nome => new Cliente(nome, agora.AddDays(-90))).ToList();
        for (var i = 0; i < outros.Count; i++)
            outros[i].Editar(outros[i].Nome, $"contato{i + 3}@cliente.example", $"(16) 5555-010{i + 3}", null, null);
        db.Clientes.AddRange(outros);
        await db.SaveChangesAsync(); // gera os números dos clientes, usados abaixo

        // Os outros clientes não têm conta, então os chamados deles foram abertos pelo técnico, por telefone.
        var tecnico = contas[EmailTecnico].Id;
        var chamados = DadosFicticios.Criar(
            [
                (padaria.ClienteId!.Value, padaria.Id),
                (clinica.ClienteId!.Value, clinica.Id),
                .. outros.Select(c => (c.Id, tecnico))
            ],
            [tecnico, contas[EmailBruna].Id, contas[EmailRafael].Id], agora);
        db.Chamados.AddRange(chamados);

        var mensal = new RelatorioMensal(padaria.ClienteId!.Value, agora.DiaEmBrasilia().AddMonths(-1));
        mensal.Escrever("Trocar a bateria do nobreak do caixa e fazer uma limpeza nos computadores da recepção.");
        mensal.Liberar(agora);
        db.RelatoriosMensais.Add(mensal);

        // Alguns avisos já esperando, para o sino não começar vazio.
        Aviso Avisar(string para, string titulo, string autor, string acao, double horasAtras) =>
            new(contas[para].Id, chamados.Last(c => c.Titulo == titulo), contas[autor].Id, acao, agora.AddHours(-horasAtras));
        db.Avisos.AddRange(
            Avisar(EmailTecnico, "Internet lenta na sala de espera", EmailCliente, "respondeu", 23),
            Avisar(EmailTecnico, "Impressora de etiquetas falhando", EmailOutroCliente, "abriu um chamado novo", 2),
            Avisar(EmailTecnico, "Computador do caixa não liga", EmailCliente, "abriu um chamado novo", 0.5),
            Avisar(EmailCliente, "Internet lenta na sala de espera", EmailTecnico, "fez uma pergunta", 24),
            Avisar(EmailCliente, "Notebook do gerente reiniciando sozinho", EmailBruna, "fez uma pergunta", 5));
        await db.SaveChangesAsync();
    }

    private static async Task CriarContaAsync(UserManager<Usuario> usuarios, string email, string nome, string perfil)
    {
        if (await usuarios.FindByEmailAsync(email) is { } existente)
        {
            if (!await usuarios.HasPasswordAsync(existente))
                Inicializador.Verificar(await usuarios.AddPasswordAsync(existente, Senha));
            return;
        }

        var usuario = new Usuario { UserName = email, Email = email, NomeCompleto = nome };
        if (perfil == Perfis.Cliente)
            usuario.Cliente = new Cliente(nome, DateTime.UtcNow);
        Inicializador.Verificar(await usuarios.CreateAsync(usuario, Senha));
        Inicializador.Verificar(await usuarios.AddToRoleAsync(usuario, perfil));
    }
}
