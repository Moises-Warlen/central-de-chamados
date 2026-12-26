using CentralChamados.Web.Dominio;
using CentralChamados.Web.Infra;

namespace CentralChamados.Web.Dados;

/// <summary>Monta os chamados inventados da demonstração. O resultado é sempre o mesmo, contado a partir de hoje.</summary>
public static class DadosFicticios
{
    public static readonly string[] OutrosClientes =
        ["Escola Exemplo", "Farmácia Exemplo", "Hotel Exemplo", "Mercado Exemplo", "Oficina Exemplo"];

    public static byte[] ImagemDeExemplo { get; } = LerImagem();

    private record Problema(string Titulo, string Descricao, string Solucao, Prioridade Prioridade, TipoDeProblema Tipo);

    private static readonly Problema[] Problemas =
    [
        new("Impressora fiscal sem comunicação", "O caixa mostra erro ao imprimir o cupom.", "Porta da impressora corrigida e teste de impressão feito.", Prioridade.Alta, TipoDeProblema.Impressora),
        new("Criar e-mail para funcionária nova", "Ela começa na segunda-feira.", "Conta criada e configurada no computador e no celular.", Prioridade.Baixa, TipoDeProblema.Acesso),
        new("Computador muito lento", "Demora dez minutos para ligar.", "Disco trocado por SSD e sistema reinstalado.", Prioridade.Media, TipoDeProblema.Computador),
        new("Sem internet no segundo andar", "Só o térreo está funcionando.", "Cabo do switch refeito e portas testadas.", Prioridade.Alta, TipoDeProblema.Rede),
        new("Backup não terminou esta semana", "Recebemos um aviso de falha.", "Espaço liberado e cópia executada com sucesso.", Prioridade.Alta, TipoDeProblema.Seguranca),
        new("Instalar pacote de escritório", "São dois computadores da recepção.", "Programas instalados e ativados.", Prioridade.Baixa, TipoDeProblema.Sistema),
        new("Câmera da entrada sem imagem", "A tela fica preta desde ontem.", "Fonte da câmera trocada.", Prioridade.Media, TipoDeProblema.Outro),
        new("Teclado com teclas falhando", "As letras A e S não funcionam.", "Teclado trocado por um novo.", Prioridade.Baixa, TipoDeProblema.Computador),
        new("Servidor de arquivos fora do ar", "Ninguém consegue abrir as planilhas.", "Serviço reiniciado e disco verificado.", Prioridade.Critica, TipoDeProblema.Rede),
        new("Trocar a senha do Wi-Fi", "Muita gente de fora está usando.", "Senha trocada e rede de visitantes separada.", Prioridade.Media, TipoDeProblema.Rede),
        new("Vírus em um notebook", "Aparecem propagandas o tempo todo.", "Vírus removido e antivírus atualizado.", Prioridade.Critica, TipoDeProblema.Seguranca),
        new("Telefone IP sem ramal", "O aparelho mostra a mensagem de registro.", "Ramal registrado de novo na central.", Prioridade.Media, TipoDeProblema.Outro),
        new("Configurar impressora na rede", "Queremos imprimir de todos os computadores.", "Impressora instalada em cinco computadores.", Prioridade.Baixa, TipoDeProblema.Impressora),
        new("Sistema de vendas não abre", "Aparece um erro de conexão.", "Endereço do banco corrigido na configuração.", Prioridade.Critica, TipoDeProblema.Sistema),
        new("Nobreak apitando sem parar", "Apita mesmo com energia.", "Bateria do nobreak trocada.", Prioridade.Alta, TipoDeProblema.Computador)
    ];

    /// <summary>Cria 50 chamados, com histórico, em ordem de abertura.</summary>
    /// <param name="clientes">O primeiro é o cliente da demonstração, com mais chamados. O segundo é a clínica.</param>
    /// <param name="tecnicos">O primeiro é o técnico da demonstração.</param>
    /// <param name="agora">Momento usado como referência para as datas.</param>
    public static List<Chamado> Criar(
        IReadOnlyList<(int Id, string AbertoPorId)> clientes, IReadOnlyList<string> tecnicos, DateTime agora)
    {
        var lista = new List<Chamado>();

        // Chamados antigos, já encerrados. Os números espalham clientes, técnicos e horários sem usar sorteio.
        for (var i = 0; i < 40; i++)
        {
            var problema = Problemas[i % Problemas.Length];
            var cliente = clientes[i % 3 == 0 ? 0 : 1 + (i / 3 + i % 3) % (clientes.Count - 1)];
            var tecnico = tecnicos[i % tecnicos.Count];
            var aberto = Horario(agora, diasAtras: 2 + i * 5 / 4, hora: 8 + i * 7 % 9, minuto: i * 13 % 60);

            var chamado = new Chamado(
                problema.Titulo, problema.Descricao, problema.Prioridade, cliente.Id, cliente.AbertoPorId, aberto, problema.Tipo);
            lista.Add(chamado);
            if (i % 13 == 5)
            {
                chamado.Cancelar(cliente.AbertoPorId, aberto.AddMinutes(25));
                continue;
            }

            chamado.Assumir(tecnico, aberto.AddMinutes(10 + i % 5 * 12));
            if (i % 4 == 1)
            {
                chamado.AguardarCliente(tecnico, "Posso ir aí hoje à tarde?", aberto.AddMinutes(75));
                chamado.Comentar(cliente.AbertoPorId, ehTecnico: false, "Pode sim, estaremos aqui.", aberto.AddMinutes(110));
            }
            var fim = aberto.AddHours(3 + i % 6 * 5);
            chamado.Concluir(tecnico, problema.Solucao, 20 + i * 17 % 90, fim);
            if (i % 11 == 7)
            {
                chamado.Reabrir(cliente.AbertoPorId, "O problema voltou no dia seguinte.", fim.AddHours(1));
                chamado.Assumir(tecnico, fim.AddHours(2));
                chamado.Concluir(tecnico, problema.Solucao + " Peça com defeito trocada.", 30, fim.AddHours(4));
            }
        }

        lista.AddRange(CriarEmAberto(clientes, tecnicos, agora));
        return lista.OrderBy(c => c.AbertoEm).ToList();
    }

    private static IEnumerable<Chamado> CriarEmAberto(
        IReadOnlyList<(int Id, string AbertoPorId)> clientes, IReadOnlyList<string> tecnicos, DateTime agora)
    {
        var (padaria, clinica, tecnico) = (clientes[0], clientes[1], tecnicos[0]);

        Chamado Novo((int Id, string AbertoPorId) cliente, string titulo, string descricao, Prioridade prioridade, TipoDeProblema tipo, double horasAtras) =>
            new(titulo, descricao, prioridade, cliente.Id, cliente.AbertoPorId, agora.AddHours(-horasAtras), tipo);

        yield return Novo(padaria, "Computador do caixa não liga", "Já testei outra tomada e nada.", Prioridade.Critica, TipoDeProblema.Computador, 0.5);
        yield return Novo(clientes[3], "Liberar acesso à pasta do financeiro", "A pessoa mudou de setor.", Prioridade.Baixa, TipoDeProblema.Acesso, 3);
        yield return Novo(clientes[4], "Monitor piscando na recepção", "Começou hoje cedo.", Prioridade.Media, TipoDeProblema.Computador, 4);

        var etiquetas = Novo(clinica, "Impressora de etiquetas falhando", "A impressão sai com faixas brancas.", Prioridade.Media, TipoDeProblema.Impressora, 2);
        etiquetas.Anexar(clinica.AbertoPorId, "etiqueta-com-falha.png", ImagemDeExemplo, 0, agora.AddHours(-1.9));
        yield return etiquetas;

        var internet = Novo(padaria, "Internet lenta na sala de espera", "O Wi-Fi fica lento no fim da tarde.", Prioridade.Media, TipoDeProblema.Rede, 27);
        internet.Assumir(tecnico, agora.AddHours(-26));
        internet.Editar(tecnico, ehTecnico: true, internet.Titulo, internet.Descricao, Prioridade.Alta, agora.AddHours(-25.5));
        internet.AguardarCliente(tecnico, "Vou medir o sinal hoje às 16h. Pode ser?", agora.AddHours(-24));
        internet.Comentar(padaria.AbertoPorId, ehTecnico: false, "Pode vir, estaremos aqui.", agora.AddHours(-23));
        yield return internet;

        var scanner = Novo(clientes[2], "Scanner não envia para o e-mail", "Dá erro de senha ao enviar.", Prioridade.Media, TipoDeProblema.Impressora, 30);
        scanner.Assumir(tecnicos[1], agora.AddHours(-28));
        yield return scanner;

        var tablet = Novo(clientes[5], "Tablet da vistoria sem carga", "Não carrega em nenhum cabo.", Prioridade.Alta, TipoDeProblema.Computador, 22);
        tablet.Assumir(tecnicos[2], agora.AddHours(-21));
        yield return tablet;

        var licenca = Novo(clientes[3], "Licença do antivírus vencendo", "O aviso aparece em 12 computadores.", Prioridade.Alta, TipoDeProblema.Seguranca, 46);
        licenca.Assumir(tecnico, agora.AddHours(-45));
        licenca.AguardarCliente(tecnico, "Enviei o orçamento da renovação. Posso seguir?", agora.AddHours(-6));
        yield return licenca;

        var notebook = Novo(padaria, "Notebook do gerente reiniciando sozinho", "Reinicia quando abre muitas planilhas.", Prioridade.Media, TipoDeProblema.Computador, 40);
        notebook.Assumir(tecnicos[1], agora.AddHours(-39));
        notebook.AguardarCliente(tecnicos[1], "Consegue deixar o notebook comigo amanhã cedo?", agora.AddHours(-5));
        yield return notebook;

        var leitor = Novo(clientes[4], "Leitor de código de barras sem resposta", "Parou no caixa 2.", Prioridade.Alta, TipoDeProblema.Computador, 47);
        leitor.Assumir(tecnicos[2], agora.AddHours(-46));
        leitor.Concluir(tecnicos[2], "Cabo do leitor trocado.", 25, agora.AddHours(-44));
        leitor.Reabrir(clientes[4].AbertoPorId, "Voltou a falhar hoje de manhã.", agora.AddHours(-1));
        yield return leitor;
    }

    private static DateTime Horario(DateTime agora, int diasAtras, int hora, int minuto) =>
        agora.DiaEmBrasilia().AddDays(-diasAtras).InicioDoDiaEmUtc().AddHours(hora).AddMinutes(minuto);

    private static byte[] LerImagem()
    {
        using var origem = typeof(DadosFicticios).Assembly.GetManifestResourceStream("etiqueta.png")!;
        using var memoria = new MemoryStream();
        origem.CopyTo(memoria);
        return memoria.ToArray();
    }
}
