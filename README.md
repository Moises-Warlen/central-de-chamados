# Central de Chamados

Sistema de chamados e ordens de serviço para uma pequena empresa de suporte de TI. O técnico cadastra o cliente e convida as pessoas dele. O cliente abre o chamado, o técnico assume, conversa, registra a solução e gera a ordem de serviço para imprimir.

**[Abrir a demonstração](https://central-chamados-demo.azurewebsites.net/Conta/Entrar)**, com dados fictícios. A primeira abertura pode demorar um pouco, porque o servidor é gratuito.

É um projeto de portfólio, feito para ser usado também no atendimento de clientes reais.

![Painel inicial](docs/painel.png)

## O que o sistema faz

- **Clientes:** cadastrar, editar, buscar, desativar e excluir, com lista em páginas.
- **Acesso por convite:** a pessoa recebe um link que vale 24 horas e cria a própria senha. Não há cadastro aberto.
- **Painel** na primeira tela, com os números do momento, um gráfico dos últimos 14 dias e o que atender primeiro.
- **Chamados** com seis status: aberto, em andamento, aguardando cliente, reaberto, concluído e cancelado. O técnico também pode transferir para um colega.
- **Histórico** de cada chamado: quem mudou, o quê e quando.
- **Arquivos** JPG, PNG e PDF de até 5 MB, com o tipo conferido pelo conteúdo.
- **Filtros** por status, prioridade, cliente, técnico e data, com busca, ordem e páginas.
- **Dois perfis:** o cliente só vê os chamados da própria empresa, e o técnico atende todos e pode abrir um chamado em nome do cliente.
- **Ordem de serviço** pronta para imprimir, com solução e tempo trabalhado.
- **Avisos no sininho** quando entra um chamado novo ou alguém responde, sem recarregar a página. Com e-mail configurado, o aviso também vai por e-mail.
- **Relatórios** por período, por cliente, técnico e prioridade, para imprimir, salvar em PDF ou baixar em planilha. O cliente tem os dele, só com os dados da própria empresa.
- **Rankings** de clientes com mais chamados, técnicos que mais resolveram e problemas mais comuns, nos relatórios e no painel. Só a equipe vê os rankings de clientes e técnicos.
- **Relatório mensal** de cada cliente, com o problema, a solução e o tempo de cada chamado, o total do mês e as recomendações. O técnico revisa antes de liberar.
- **Senha:** recuperação por e-mail, troca pelo próprio usuário e bloqueio de 5 minutos depois de 5 erros.
- **Privacidade:** aviso ao cliente e botão para apagar os dados pessoais sem perder o histórico.
- **API REST** documentada no Swagger, com login por token.

| Login | Lista com filtros |
| --- | --- |
| ![Login](docs/login.png) | ![Lista de chamados](docs/lista.png) |

| Atendimento | Ordem de serviço |
| --- | --- |
| ![Tela de atendimento](docs/detalhes.png) | ![Ordem de serviço](docs/ordem-de-servico.png) |

| Cliente | Relatórios |
| --- | --- |
| ![Cadastro do cliente](docs/cliente.png) | ![Relatórios](docs/relatorios.png) |

![Relatório mensal do cliente](docs/relatorio-mensal.png)

## API

Com o sistema rodando em desenvolvimento, abra `/swagger`. Chame `POST /api/entrar`, copie o `accessToken` e cole no botão **Authorize**.

| Endpoint | O que faz | Quem pode |
| --- | --- | --- |
| `POST /api/entrar` | Troca e-mail e senha por um token de 1 hora | Todos |
| `GET /api/chamados` | Lista com filtro e paginação | Quem tem login |
| `GET /api/chamados/{id}` | Mostra um chamado | A empresa do chamado e técnicos |
| `POST /api/chamados` | Abre um chamado | Cliente, ou técnico informando o `clienteId` |
| `PUT /api/chamados/{id}` | Edita | A empresa, enquanto está aberto, e técnicos |
| `POST /api/chamados/{id}/assumir` | Assume | Técnico |
| `POST /api/chamados/{id}/concluir` | Conclui com solução e tempo | Técnico responsável |
| `POST /api/chamados/{id}/cancelar` | Cancela, se ninguém assumiu | A empresa do chamado e técnicos |
| `POST /api/chamados/{id}/aguardar` e `/retomar` | Pausa para o cliente responder, e retoma | Técnico responsável |
| `POST /api/chamados/{id}/reabrir` | Reabre, com o motivo | A empresa do chamado e técnicos |
| `POST /api/chamados/{id}/anexos` e `GET .../anexos/{anexoId}` | Envia e baixa arquivos | A empresa do chamado e técnicos |
| `POST /api/chamados/{id}/comentarios` | Comenta | A empresa do chamado e técnicos |
| `GET`, `POST /api/clientes` | Lista e cadastra clientes | Técnico |
| `GET`, `PUT`, `DELETE /api/clientes/{id}` | Mostra, edita e exclui um cliente | Técnico |

Quando uma regra impede a ação, a resposta é 409 com o motivo.

![Documentação no Swagger](docs/swagger.png)

## Tecnologias

C#, ASP.NET Core 10 (MVC), Entity Framework Core, SQL Server, ASP.NET Core Identity, MailKit, OpenAPI com Swagger, Bootstrap, xUnit e Docker. A letra é a Roboto, com licença livre (OFL).

## Como rodar com Docker

1. Copie `.env.example` para `.env` e preencha as senhas e o e-mail do primeiro técnico.
2. Rode `docker compose up --build`.
3. Abra http://localhost:8080 e entre com o e-mail e a senha do técnico. Para entrar como cliente, cadastre um em **Clientes**, crie um acesso e abra o link que aparece na tela em uma janela anônima.

## Como rodar no Windows, sem Docker

Você precisa do SDK do .NET 10 e do SQL Server LocalDB, que pode ser instalado com o Visual Studio. No PowerShell, na pasta do projeto:

```
dotnet user-secrets set "TecnicoInicial:Email" "seu-email" --project src/CentralChamados.Web
dotnet user-secrets set "TecnicoInicial:Senha" "sua-senha" --project src/CentralChamados.Web
dotnet run --project src/CentralChamados.Web --launch-profile http
```

Abra http://localhost:5119. O banco é criado sozinho na primeira vez.

## Modo de demonstração

Com `Demonstracao__Ativa=true`, o visitante entra com um clique, ou com a senha pública que aparece na tela, em contas fictícias. São 50 chamados inventados. Os convites ficam desligados, os arquivos enviados são trocados por uma imagem de exemplo, e os dados voltam ao início de hora em hora. Esse modo precisa de um banco separado e não inicia se encontrar contas reais.

A cada mudança na `main`, o GitHub Actions roda os testes e publica a demonstração. O passo a passo está em [docs/publicar-no-azure.md](docs/publicar-no-azure.md).

## Produção

O roteiro para clientes reais está em [docs/producao.md](docs/producao.md): custo, usuário do banco com poucas permissões, e-mail, backup e a lista de conferência. Esse ambiente fica separado da demonstração e ainda não foi criado.

## Testes

```
dotnet test
```

Os 100 testes cobrem as regras do chamado, histórico, arquivos, filtros, clientes e convites, senhas, avisos, relatórios, permissões, a API e o modo de demonstração. Eles usam SQLite em memória, então rodam sem SQL Server.

## Como o código está organizado

| Pasta em `src/CentralChamados.Web` | O que tem |
| --- | --- |
| `Dominio` | `Chamado` e as regras de cada mudança de status |
| `Servicos` | Casos de uso, chamados pelas telas e pela API |
| `Dados` | Entity Framework, migrations e criação do primeiro técnico |
| `Controllers` e `Views` | Telas |
| `Api` | Endpoints REST e a documentação deles |
| `Email` | Envio por SMTP e a fila em segundo plano |
| `Infra` | Login, planilha, datas, textos e mensagens de erro em português |

## Decisões

- **As regras ficam em `Chamado`.** As propriedades só mudam pelos métodos da classe, então nenhuma tela consegue pular uma regra.
- **Toda página exige login por padrão.** Só as páginas marcadas como públicas abrem sem conta.
- **Chamado de outro cliente responde 404**, para não revelar que ele existe.
- **O histórico é escrito pela própria classe `Chamado`.** Quem muda um dado não consegue esquecer de registrar.
- **Os arquivos ficam no banco**, para entrar no mesmo backup, e sempre são baixados, nunca abertos como página.
- **Desativar é diferente de excluir.** Cliente com chamados só pode ser desativado ou ter os dados pessoais apagados, para o histórico continuar certo.
- **A tela de recuperar senha responde igual para qualquer e-mail**, para não revelar quem tem conta.
- **O token da API para de valer na hora** quando a pessoa perde o acesso ou troca a senha.
- **Dois técnicos não assumem o mesmo chamado.** O status é conferido no próprio `UPDATE`, e o segundo recebe um aviso.
- **Os relatórios do cliente ignoram o filtro de empresa.** O serviço usa sempre a empresa de quem está logado, mesmo que o endereço seja alterado à mão.
- **O aviso por e-mail leva só o título e o link.** A descrição e as respostas ficam no sistema, que exige login.
- **Há um limite de 30 envios por minuto por endereço**, contra robôs.
- **Nenhuma senha fica no código.** Elas vêm do `.env` ou dos segredos do usuário do .NET.

## O que falta

- Envio automático do relatório mensal, sem precisar da revisão do técnico.
- Antivírus nos arquivos enviados.
- Equipamentos e contratos de cada cliente.
- Valores e peças na ordem de serviço.
- Prazo de atendimento por prioridade.
- Verificação em duas etapas no login.
