# Publicar a demonstração no Azure

Este roteiro usa só as opções gratuitas e dados fictícios. Confira o custo estimado de cada recurso antes de criar.

## O que é criado

| Recurso | Plano | Limites |
| --- | --- | --- |
| App Service (Linux) | F1, gratuito | 60 minutos de CPU por dia, 1 GB de memória, 165 MB de saída por dia, endereço `azurewebsites.net` com HTTPS |
| Azure SQL Database | Oferta gratuita | 100 mil segundos de vCore por mês e 32 GB; pausa ao atingir o limite |

O plano F1 dorme sem uso, então a primeira visita pode demorar. Os limites foram conferidos em dezembro de 2026 nas páginas de [limites do App Service](https://learn.microsoft.com/en-us/azure/azure-resource-manager/management/azure-subscription-service-limits) e da [oferta gratuita do SQL](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-offer?view=azuresql).

## 1. Criar os recursos

Contas novas podem não ter cota do plano F1 em algumas regiões. Se aparecer "additional quota", tente outra. Em dezembro de 2026, `westus3` aceitou.

No Cloud Shell (Bash), troque os nomes, que precisam ser únicos no Azure:

```
GRUPO=rg-central-chamados
REGIAO=westus3
SITE=central-chamados-SEUNOME
SERVIDOR=sql-central-chamados-SEUNOME
EU_NOME=$(az ad signed-in-user show --query userPrincipalName -o tsv)
EU_ID=$(az ad signed-in-user show --query id -o tsv)

az group create -n $GRUPO -l $REGIAO

az appservice plan create -g $GRUPO -n plano-gratuito --is-linux --sku F1
az webapp create -g $GRUPO -p plano-gratuito -n $SITE --runtime "DOTNETCORE:10.0" \
  --https-only true --assign-identity "[system]" --basic-auth Disabled

az sql server create -g $GRUPO -n $SERVIDOR -l $REGIAO --enable-ad-only-auth \
  --external-admin-principal-type User --external-admin-name "$EU_NOME" --external-admin-sid $EU_ID
az sql server firewall-rule create -g $GRUPO -s $SERVIDOR -n azure --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0
az sql db create -g $GRUPO -s $SERVIDOR -n CentralChamados -e GeneralPurpose -f Gen5 -c 2 \
  --compute-model Serverless --use-free-limit true --free-limit-exhaustion-behavior AutoPause \
  --backup-storage-redundancy Local
```

O servidor de banco não tem senha. O site entra com a identidade gerenciada dele, criada por `--assign-identity`. A regra `0.0.0.0` libera a rede para serviços do Azure, e o acesso ainda exige essa identidade.

## 2. Dar acesso ao site no banco

No portal, abra o banco, entre em **Editor de consultas** com a sua conta e rode, com o nome do seu site:

```sql
CREATE USER [central-chamados-SEUNOME] FROM EXTERNAL PROVIDER;
ALTER ROLE db_datareader ADD MEMBER [central-chamados-SEUNOME];
ALTER ROLE db_datawriter ADD MEMBER [central-chamados-SEUNOME];
ALTER ROLE db_ddladmin ADD MEMBER [central-chamados-SEUNOME];
```

O `db_ddladmin` permite que as migrations criem as tabelas.

## 3. Configurar o site

```
az webapp config appsettings set -g $GRUPO -n $SITE --settings \
  ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
  Banco__AplicarMigracoes=true \
  Demonstracao__Ativa=true \
  Api__MostrarSwagger=true \
  ConnectionStrings__Padrao="Server=$SERVIDOR.database.windows.net;Database=CentralChamados;Authentication=Active Directory Default;Encrypt=True;Connect Timeout=60"
```

## 4. Ligar o GitHub ao site

O arquivo [testar-e-publicar.yml](../.github/workflows/testar-e-publicar.yml) roda os testes e publica a cada mudança na `main`. O GitHub entra no Azure com uma identidade federada, sem senha guardada, que só pode alterar o site:

```
USUARIO=SEU-USUARIO
DONO_ID=$(curl -s https://api.github.com/users/$USUARIO | jq .id)
REPO_ID=NUMERO-DO-REPOSITORIO

az identity create -g $GRUPO -n github-central-chamados -l $REGIAO
az identity federated-credential create -g $GRUPO --identity-name github-central-chamados -n main \
  --issuer https://token.actions.githubusercontent.com --audiences api://AzureADTokenExchange \
  --subject "repo:$USUARIO@$DONO_ID/central-de-chamados@$REPO_ID:ref:refs/heads/main"
az role assignment create --role "Website Contributor" --assignee-principal-type ServicePrincipal \
  --assignee-object-id $(az identity show -g $GRUPO -n github-central-chamados --query principalId -o tsv) \
  --scope $(az webapp show -g $GRUPO -n $SITE --query id -o tsv)
```

O número do repositório aparece em `gh api repos/SEU-USUARIO/central-de-chamados --jq .id`. Repositórios antigos podem usar o formato sem os números. Se o login falhar com `AADSTS700213`, a mensagem mostra o `subject` exato que o GitHub enviou.

No GitHub, em **Settings > Secrets and variables > Actions > Variables**, crie `AZURE_CLIENT_ID`, `AZURE_TENANT_ID` e `AZURE_SUBSCRIPTION_ID`. Troque também o nome do site no arquivo do workflow.

## Evitar cobranças

- Confirme no portal que o plano do site é **F1** e que o banco mostra a oferta gratuita com pausa automática.
- Não escolha a opção de continuar usando o banco com cobrança. A Microsoft não deixa voltar atrás.
- Crie um orçamento em **Gerenciamento de Custos** com aviso por e-mail. O aviso não bloqueia gastos.
- A conta gratuita tem um limite de gastos. Depois do crédito, ou de 30 dias, a Microsoft pede a mudança para pagamento por uso, que **não tem** esse limite. Sem a mudança, os serviços param.
- Para apagar tudo: `az group delete -n rg-central-chamados`.
