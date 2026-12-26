# Colocar em produção

O ambiente de clientes reais fica **separado da demonstração**: outro site, outro banco e outro grupo de recursos. A publicação automática do GitHub só alcança a demonstração.

## O que o plano gratuito não atende

- O site gratuito (F1) tem 60 minutos de CPU por dia. Quando acabam, ele sai do ar até o dia seguinte.
- Ele dorme sem uso, não aceita domínio próprio e a Microsoft não garante disponibilidade.
- O banco gratuito pausa ao atingir o limite do mês.

## Custo estimado

Preços da Microsoft para a região Sul do Brasil em 25 de dezembro de 2026, sem impostos. O valor muda com o tempo.

| Recurso | Plano | Por mês |
| --- | --- | --- |
| Site | App Service B1 Linux | cerca de R$ 86 |
| Banco | Azure SQL Basic (2 GB) | cerca de R$ 35 |
| E-mail | Um serviço SMTP com plano gratuito, como o Brevo (300 por dia, com a marca deles) | R$ 0 |
| **Total** | | **cerca de R$ 120** |

A assinatura precisa ser de pagamento por uso, que não tem limite de gastos. Crie um orçamento com aviso por e-mail antes de criar os recursos.

## 1. Criar os recursos

Siga [publicar-no-azure.md](publicar-no-azure.md) com outros nomes e estas trocas: `--sku B1` no site, e no banco `--service-objective Basic` no lugar das opções de oferta gratuita. Depois ligue o `--always-on true` em `az webapp config set`.

## 2. Usuário do banco com poucas permissões

O site só lê e grava dados. Ele não cria nem apaga tabelas:

```sql
CREATE USER [NOME-DO-SITE] FROM EXTERNAL PROVIDER;
ALTER ROLE db_datareader ADD MEMBER [NOME-DO-SITE];
ALTER ROLE db_datawriter ADD MEMBER [NOME-DO-SITE];
```

As tabelas são criadas por uma pessoa, do computador dela, antes de publicar cada versão que tenha uma migration nova. Libere o seu IP no firewall do banco e rode `az login` antes:

```
dotnet ef database update --project src/CentralChamados.Web --connection "Server=SERVIDOR.database.windows.net;Database=CentralChamados;Authentication=Active Directory Default;Encrypt=True"
```

## 3. Configurar o site

| Configuração | Valor |
| --- | --- |
| `ConnectionStrings__Padrao` | A mesma do outro roteiro, com o servidor novo |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` |
| `AllowedHosts` | O endereço do site, sem `https://` |
| `Site__Endereco` | O endereço completo, com `https://` |
| `TecnicoInicial__Email`, `__Senha`, `__Nome` | Primeiro técnico. Apague a senha daqui depois de entrar |
| `Email__Servidor`, `__Porta`, `__Usuario`, `__Senha`, `__Remetente` | Dados do serviço de e-mail |
| `Empresa__Nome` | Nome que sai no relatório mensal. O padrão é NexaCore TI |
| `Privacidade__Responsavel`, `Privacidade__Contato` | Nome e e-mail que aparecem no aviso de privacidade |

Não ligue `Demonstracao__Ativa`, `Banco__AplicarMigracoes` nem `Api__MostrarSwagger`.

Sem servidor de e-mail, o sistema funciona: o técnico recebe o link do convite na tela e entrega para a pessoa. A recuperação de senha pelo próprio cliente só existe com e-mail. Os avisos continuam aparecendo no sininho, e o relatório mensal pode ser liberado na tela ou salvo em PDF.

## 4. Backup

O Azure SQL faz cópias automáticas e permite voltar a qualquer momento dos últimos 7 dias. A restauração cria um banco novo e não mexe no atual:

```
az sql db restore -g GRUPO -s SERVIDOR -n CentralChamados --dest-name CentralChamados-teste --time "2027-01-10T15:00:00"
```

A hora é em UTC. Faça esse teste antes de abrir para clientes e confira os dados. Apague o banco de teste depois, porque ele também é cobrado. Os arquivos dos chamados também ficam no banco e contam no limite de 2 GB do plano Basic. Para guardar cópias por mais de 7 dias, exporte o banco uma vez por mês.

## 5. Antes de abrir para clientes

- [ ] Restaurar um backup de teste.
- [ ] Enviar um convite e uma recuperação de senha para um e-mail seu.
- [ ] Abrir um chamado de teste e conferir se o aviso chega por e-mail.
- [ ] Liberar um relatório mensal de teste para um e-mail seu.
- [ ] Revisar o aviso de privacidade em `/Privacidade`, de preferência com um advogado.
- [ ] Combinar com cada cliente como ele pede a correção ou a exclusão dos dados.
- [ ] Conferir se o orçamento com aviso está ativo.

## Próxima etapa: envio automático do relatório mensal

Hoje o técnico escolhe o cliente e o mês, revisa e libera. O envio sozinho todo começo de mês ainda não existe. Ele precisa de uma tarefa agendada e do e-mail funcionando, então fica para depois que o ambiente real estiver no ar.
