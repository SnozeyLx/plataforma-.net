# MinhaPlataforma.Games

Base da plataforma em .NET 10, com autenticação ASP.NET Core Identity, MySQL, portal Next.js e o primeiro protótipo de matchmaking/handshake para partidas UDP.

## Projetos

- `Plataforma.Core`: contratos e tipos compartilhados.
- `Plataforma.Database`: Identity, contexto MySQL e migrations.
- `Plataforma.AuthApi`: registro, login, refresh, logout e perfil autenticado.
- `Plataforma.Gateway`: entrada HTTP; o proxy YARP ainda não está configurado.
- `Games.MassiveServer`: fila para partidas de 1 a 50 jogadores, validação de token pela Auth API e handshake UDP com ticket de uso único (LiteNetLib).
- `Games.CoopServer`: processo separado para partidas cooperativas de 1 a 10 jogadores; compartilha o transporte e a autenticação, mas tem fila e porta UDP próprias.

## Requisitos

- .NET 10 SDK
- Docker Compose

## Banco local

1. Copie `.env.example` para `.env`, substitua as senhas e configure `JWT_SIGNING_KEY_BASE64` com uma chave aleatória Base64 de pelo menos 32 bytes.
2. Execute `docker compose up --build -d`.
3. Confira o estado dos serviços e a execução das migrations com `docker compose ps` e `docker compose logs migrations`.

O Compose sobe MySQL, Auth API, servidores Massive e Coop, e portal web. O volume `mysql_data` preserva os dados entre reinicializações. As portas HTTP e UDP são publicadas somente em `127.0.0.1`; antes de acesso externo, configure um proxy HTTPS e proteja também o transporte UDP. O arquivo `.env` é local e não deve ser enviado ao Git.

## Deploy privado em Linux com CyberPanel

Docker e PM2 podem coexistir, mas o portal desta plataforma é executado pelo serviço `web` do Docker Compose, não pelo PM2. No CyberPanel/OpenLiteSpeed, encaminhe o domínio do portal por HTTPS para `127.0.0.1:${WEB_PORT:-3000}` e os subdomínios das APIs para as portas locais correspondentes. O PM2 pode continuar gerenciando outros aplicativos do servidor.

### Deploy automático pelo GitHub Actions

O workflow `.github/workflows/deploy-production.yml` valida o build e os testes unitários (.NET) e o lint/TypeScript do portal antes de conectar ao servidor, e faz deploy seletivo em produção após pushes para `main`:

- Atualiza `mysql`, `auth-api` e `web` quando há alterações em Auth API, banco, projetos compartilhados, Compose ou portal.
- Atualiza `massive-server` e `coop-server` apenas quando há alterações em `Games.MassiveServer`, `Games.CoopServer`, `Plataforma.Core`, `Directory.Build.props` ou `docker-compose.yml` (evitando derrubar partidas ativas quando só o portal ou a Auth API mudam).
- Também pode ser iniciado manualmente em **Actions → Deploy platform production → Run workflow**, escolhendo se deseja atualizar plataforma e/ou servidores de jogo.

Cadastre em **Settings → Secrets and variables → Actions → Variables**:

- `PLATFORM_DEPLOY_HOST`: hostname ou IP SSH do servidor.
- `PLATFORM_DEPLOY_PORT`: porta SSH, se diferente de `22` (padrão do workflow).
- `PLATFORM_DEPLOY_USER`: usuário Linux que fará o deploy.
- `PLATFORM_DEPLOY_PATH`: caminho absoluto do clone da plataforma no servidor.

Cadastre em **Repository secrets**:

- `PLATFORM_DEPLOY_SSH_PRIVATE_KEY`: chave privada exclusiva para o workflow.
- `PLATFORM_DEPLOY_KNOWN_HOSTS`: linha de `known_hosts` do servidor, obtida e verificada por um canal confiável.

Instale a chave pública correspondente em `~/.ssh/authorized_keys` do usuário de deploy. Esse usuário precisa poder executar `git pull` no clone e Docker Compose sem prompt interativo. O checkout precisa estar na branch `main`, e `.env.production` permanece no servidor, fora do Git. O workflow valida a configuração e atualiza `mysql`, `auth-api` e `web`; mudanças nos servidores de jogo continuam exigindo deploy separado.

1. No servidor, confirme `docker --version`, `docker compose version` e as portas TCP `13306`, `15000`–`15002`, a porta do portal definida por `WEB_PORT` (padrão `3000`) e UDP `9050`/`9051`. Se Docker não estiver instalado, instale o Docker Engine e o plugin Compose seguindo a documentação oficial para a versão do Ubuntu; não remova pacotes nem serviços PM2 existentes.
2. Clone/atualize este repositório no servidor. Copie `deploy-production.env.example` para `.env.production` e preencha as senhas, `JWT_SIGNING_KEY_BASE64` e as credenciais SMTP diretamente no servidor. Configure `EMAIL_SMTP_HOST`, `EMAIL_SMTP_PORT`, `EMAIL_SMTP_USERNAME`, `EMAIL_SMTP_PASSWORD`, `EMAIL_FROM_ADDRESS` (remetente verificado), `EMAIL_FROM_NAME` e `PASSWORD_RESET_PUBLIC_URL=https://plataforma.crefeed.com.br/redefinir-senha`. Para Brevo, use o host `smtp-relay.brevo.com`, porta `587` e a credencial SMTP, não a chave da API. Gere valores aleatórios, por exemplo com `openssl rand -hex 32` para senhas e `openssl rand -base64 48` para a chave JWT. Não envie `.env.production` por chat nem para o Git.
3. Crie registros DNS para o portal e para os subdomínios de Auth, Massive e Coop, todos apontando para o servidor. No CyberPanel/OpenLiteSpeed, configure HTTPS e proxy reverso do portal para `127.0.0.1:${WEB_PORT:-3000}` e das APIs para `127.0.0.1:15000`, `127.0.0.1:15001` e `127.0.0.1:15002`, respectivamente. Substitua os exemplos pelo domínio real e use a mesma porta configurada em `.env.production`; não publique as portas HTTP da aplicação nem a porta do MySQL diretamente na Internet.
4. Mantenha `GAME_SERVER_UDP_BIND_ADDRESS=127.0.0.1` até que o firewall da rede/provedor permita uma regra de entrada UDP para `9050` e `9051` somente a partir dos endereços dos clientes de teste. Depois de confirmar a regra, altere esse valor para `0.0.0.0`. O Docker pode contornar regras UFW convencionais para portas publicadas; prefira o firewall do provedor, anterior ao host, e verifique a regra antes de liberar o UDP. O protocolo UDP atual é de protótipo e não deve ficar aberto a qualquer origem.
5. Valide a configuração e inicie o banco, as APIs, o portal e os servidores de jogo:

   ```bash
   docker compose --env-file .env.production config --quiet
   docker compose --env-file .env.production up --build -d mysql auth-api web massive-server coop-server
   docker compose --env-file .env.production ps
   docker compose --env-file .env.production logs --tail=100 migrations auth-api web massive-server coop-server
   ```

   A Auth API mantém o key ring do ASP.NET Data Protection no volume Docker `plataforma_auth_api_data_protection_keys`. Em uma stack já existente, antes da primeira recriação da Auth API com esta configuração, copie as chaves do container atual para esse volume:

   ```bash
   set -o pipefail
   AUTH_CONTAINER=$(docker compose --env-file .env.production ps -q auth-api)
   test -n "$AUTH_CONTAINER" || { echo "Auth API container not found"; exit 1; }
   AUTH_UID=$(docker exec "$AUTH_CONTAINER" id -u)
   AUTH_GID=$(docker exec "$AUTH_CONTAINER" id -g)
   docker volume create plataforma_auth_api_data_protection_keys
   docker cp "$AUTH_CONTAINER":/home/app/.aspnet/DataProtection-Keys/. - |
     docker run --rm -i -v plataforma_auth_api_data_protection_keys:/keys busybox sh -c "tar -C /keys -xf - && chown -R $AUTH_UID:$AUTH_GID /keys"
   ```

   O volume preserva as chaves ao recriar o container, mas não criptografa os arquivos no disco do servidor. Para parar os containers sem apagar os dados, use `docker compose --env-file .env.production down` — não acrescente `-v`.
6. No componente `MassiveOnlineMenu` da cena Unity, configure `authApiBaseUrl`, `massiveServerApiBaseUrl` e `coopServerApiBaseUrl` com as URLs HTTPS reais configuradas no proxy. Os endereços UDP anunciados pelos servidores vêm de `GAME_SERVER_PUBLIC_ADDRESS` e `COOP_GAME_SERVER_PUBLIC_ADDRESS`.

O proxy HTTPS atende somente as APIs HTTP; ele não encaminha UDP. Para uma beta pública, primeiro proteja e teste o transporte UDP e prepare mitigação contra abuso e negação de serviço. A fila atual e o estado das partidas ficam em memória em um processo por modo, e o relay gera tráfego proporcional ao número de jogadores; não há escala horizontal automática.

## Configuração da API

A API exige uma connection string e uma chave de assinatura JWT via configuração do .NET. Exemplo no PowerShell:

```powershell
$env:ConnectionStrings__Platform = "Server=localhost;Port=3306;Database=plataforma;User ID=plataforma_app;Password=SUA_SENHA_LOCAL;"
$env:Jwt__Issuer = "plataforma-auth"
$env:Jwt__Audience = "plataforma-games"
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$keyBytes = New-Object 'System.Byte[]' 32
$rng.GetBytes($keyBytes)
$rng.Dispose()
$env:Jwt__SigningKeyBase64 = [Convert]::ToBase64String($keyBytes)
```

Gere uma chave diferente para cada ambiente e guarde-a em um gestor de segredos. A API falha ao iniciar se a chave for inválida ou tiver menos de 32 bytes. O access token dura 15 minutos por padrão; refresh tokens duram 14 dias.

## Migrations e execução

Execute na raiz da solution, com o MySQL local iniciado e as variáveis acima configuradas:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.12
dotnet ef database update --project .\src\Plataforma.Database\Plataforma.Database.csproj --startup-project .\src\Plataforma.AuthApi\Plataforma.AuthApi.csproj --context Plataforma.Database.PlatformDbContext
dotnet run --project .\src\Plataforma.AuthApi\Plataforma.AuthApi.csproj
```

Em desenvolvimento, a especificação OpenAPI fica disponível em `/openapi/v1.json`; `/health` verifica se a API iniciou.

## Matchmaking e servidor de jogo (protótipo)

O cliente autentica por HTTPS na Auth API, envia o access token como Bearer para `POST /api/matchmaking/tickets` e consulta o ticket até o estado `ready`. O servidor de jogo valida o token chamando a rota central `/api/auth/me`; ele não recebe a chave de assinatura JWT. Ao conectar por UDP, o cliente envia somente o `connectionTicket` aleatório, de uso único e com validade curta — nunca o access token no pacote UDP.

Rotas do servidor HTTP:

- `POST /api/matchmaking/tickets` — entra na fila; retorna `202 Accepted` e URL do ticket.
- `GET /api/matchmaking/tickets/{ticketId}` — consulta fila, partida ou expiração.
- `DELETE /api/matchmaking/tickets/{ticketId}` — cancela uma entrada na fila ou ticket de conexão ainda não consumido.
- `GET /health` — health check HTTP.

O servidor Coop também oferece salas personalizadas autenticadas pelo mesmo Bearer token:

- `GET /api/coop/lobbies` — lista salas ativas com contagem de jogadores e observadores.
- `POST /api/coop/lobbies` com `{ "name": "Friday Night Poker" }` — cria uma sala; o criador entra como jogador.
- `GET /api/coop/lobbies/{lobbyId}` — consulta membros e contagens.
- `POST /api/coop/lobbies/{lobbyId}/members` com `{ "role": "player" }` ou `{ "role": "spectator" }` — entra ou troca de papel.
- `POST /api/coop/lobbies/{lobbyId}/heartbeat` — renova a presença do membro.
- `DELETE /api/coop/lobbies/{lobbyId}/members/me` — sai da sala.

As salas aceitam até 9 jogadores e 18 observadores, ficam no processo compartilhado do Coop Server e removem membros após 20 segundos sem heartbeat. Uma sala vazia expira após um minuto. A fila genérica de matchmaking continua separada: `POST /api/coop/lobbies/{lobbyId}/connect` emite um ticket pronto e vinculado à partida daquela sala, com permissão de bots e papel do membro. O cliente Poker Party usa o transporte UDP `9051` no Desktop/Editor e a URL WebSocket anunciada pelo ticket no WebGL (configure `COOP_GAME_SERVER_PUBLIC_WS_URL`, por exemplo `wss://plataforma.crefeed.com.br/coop-api/ws/game`). O servidor executa as ações e regras de Texas Hold'em, envia snapshots específicos por jogador e mantém as cartas fechadas privadas; observadores recebem estado somente leitura. Mesas, carteiras e andamento das mãos são mantidos em memória e reiniciam se o processo for reiniciado. Para WebGL, configure a URL pública HTTP(S) da API Coop no componente `CoopLobbyApiClient` da cena inicial e inclua a origem em `CORS_ALLOWED_ORIGINS`.

O Compose executa os modos em processos isolados:

- Massive: HTTP `http://localhost:5001`, UDP `9050`, aceita de 1 a 50 jogadores. Por padrão, uma partida solo começa sem atraso e faz coalescing de estados (`MASSIVE_STATE_RELAY_INTERVAL_MS=25`).
- Coop: HTTP `http://localhost:5002`, UDP `9051`, aceita de 1 a 10 jogadores. Aguarda 2 segundos depois que o mínimo é alcançado para reunir jogadores que chegaram juntos; depois inicia mesmo com apenas um, com relay imediato (`COOP_STATE_RELAY_INTERVAL_MS=0`).

Para acompanhar os logs de rede em tempo real, abra um PowerShell na pasta do servidor e execute:

```powershell
docker compose logs -f --since 5m massive-server
```

Para o modo Coop, troque `massive-server` por `coop-server`. `Ctrl+C` encerra apenas a visualização dos logs, não o servidor. O modelo de produção usa nível `Information`; para diagnosticar temporariamente a rejeição de pacotes, defina `GAME_SERVER_LOG_LEVEL=Debug` em `.env.production` e recrie os serviços de jogo. Depois do diagnóstico, retorne para `Information`. Tickets e tokens não são registrados.

`MASSIVE_MIN_PLAYERS` define o mínimo do Massive e aceita valores de 1 a 50. `COOP_MIN_PLAYERS` define o mínimo do Coop (1 a 10); use `COOP_MIN_PLAYERS=2` se quiser exigir pelo menos dois jogadores. `COOP_MAX_PLAYERS` pode reduzir a capacidade, mas não ultrapassar dez. `COOP_MATCH_START_DELAY_SECONDS` configura a janela de agrupamento (0 a 30 segundos). Os dois modos têm fila e estado em memória separados.

O limite de 50 jogadores é por partida, não por processo: a fila pode separar grupos maiores em várias partidas, mas elas ainda são alocadas pelo mesmo processo e endereço UDP. O Compose não cria instâncias automaticamente.

O cliente de Dash & Crash usa o `connectionTicket` para conectar por UDP e enviar snapshots visuais de posição e animação; o servidor retransmite esses dados e não simula movimento, dano ou física. O modo Poker Party usa tickets de sala e o motor autoritativo do Coop Server. O estado de jogo permanece em memória no processo.

Configure `authApiBaseUrl` no componente `MassiveOnlineMenu` para o endereço da Auth API. No WebGL, `CheckWebSession` usa a origem da página e requer o portal no mesmo domínio.

Para escalar horizontalmente será necessário separar o coordenador de matchmaking dos servidores de partida, manter fila/tickets em armazenamento compartilhado e adicionar registro/health-check e alocação de instâncias por um orquestrador. Isso não está ativado nesta versão; escolher Docker Swarm, Kubernetes ou um provedor de nuvem depende do ambiente de deploy.

Os valores de tamanho de fila, atraso de agrupamento, endereço e portas são configuráveis pelo `.env` usando as variáveis `MASSIVE_*` e `COOP_*`. Os arquivos [Matchmaking.http](./src/Games.MassiveServer/Matchmaking.http) e [Matchmaking.http do Coop](./src/Games.CoopServer/Matchmaking.http) mostram como chamar as rotas; o payload inicial UDP é a string `connectionTicket` enviada pelo cliente LiteNetLib.

Para executar um servidor fora do Docker, inicie a Auth API em `http://localhost:5000` e rode o projeto desejado:

```powershell
dotnet run --project .\src\Games.MassiveServer\Games.MassiveServer.csproj
dotnet run --project .\src\Games.CoopServer\Games.CoopServer.csproj
```

Os profiles de desenvolvimento escutam Massive em HTTP `5001`/UDP `9050` e Coop em HTTP `5002`/UDP `9051`.

### Requisitos de integração para jogos clientes (Dash & Crash e futuros jogos)

> **Nota para futuros agentes e desenvolvedores:** O projeto cliente Unity (como o **Dash & Crash**, mantido em projeto separado no workspace) precisa ser ajustado para acompanhar o contrato e as proteções dos servidores abaixo antes de habilitar o modo estrito em produção.

1. **Autenticação, senha e fila HTTP:**
   - Contas criadas/redefinidas na Auth API exigem senha com mínimo de **12 caracteres**, letra maiúscula, minúscula, número e caractere especial, além de rate limit por IP (`5 req / 10s` nas rotas sensíveis de `/api/auth/*` e `10 req / 10s` para entrar na fila).
   - O jogo autentica na Auth API e envia `Authorization: Bearer <accessToken>` para `POST /api/matchmaking/tickets`, consultando `GET /api/matchmaking/tickets/{ticketId}` até `status == "ready"`.
   - Todas as validações de compra e posse ficam fora dos servidores de jogo (na Auth API). Quando `GameAuth__RequiredGameSlug` (`MASSIVE_REQUIRED_GAME_SLUG` / `COOP_REQUIRED_GAME_SLUG`) estiver configurado, o servidor de jogo consulta `GET /api/games/{slug}/entitlement` na entrada da fila e rejeita com `403` quem não possuir o jogo.
2. **Protocolo UDP v1 (`0xD5`) vs v2 (`0xD6` recomendado para produção):**
   - **Modo v1 (`0xD5`, legado/compatibilidade):** o cliente envia `connectionTicket` em texto na conexão LiteNetLib e usa pacotes `0xD5` (`ClientHello = 1`, `ClientState = 2`, `ClientGameData = 3`). Mantido apenas enquanto `GAME_SERVER_REQUIRE_ENCRYPTED_UDP=false`.
   - **Modo v2 (`0xD6`, criptografado e compacto):** `MatchmakingTicketResponse` devolve também `sessionKeyBase64` (32 bytes). O cliente **não** envia `connectionTicket` nem `accessToken` por UDP; na conexão inicial envia `[0xD6][TicketId (16B)][TimestampUnixMs (8B)][HMAC-SHA256 (32B)]` (57 bytes) e cifra todos os frames pós-connect com **AES-256-GCM** (`[0xD6][Sequence (8B)][Tag (16B)][Ciphertext]`), incrementando o `Sequence` monotonicamente para passar pela proteção contra replay.
   - Em `0xD6`, o servidor atribui um `ushort SlotId` (2 bytes) em `ServerHandshakeAccepted` (`[0xD6][13][ushort SlotId]`) e `ServerPlayerJoined` (`[0xD6][10][ushort SlotId][string UserId][string DisplayName]`), usando `SlotId` em vez da string de `UserId` nos pacotes de estado (`ServerPlayerState`), remoção (`ServerPlayerLeft`) e dados customizados (`ServerGameData`).
   - Quando todos os clientes suportarem `0xD6`, habilite `GAME_SERVER_REQUIRE_ENCRYPTED_UDP=true` e `GAME_SERVER_ENABLE_LEGACY_PING=false` em produção.
3. **Envio de dados customizados de jogo (`ClientGameData = 3` / `ServerGameData = 14`):**
   - Além de `ClientState` (25 bytes de posição/rotação/animação), clientes podem enviar eventos de gameplay até `GAME_SERVER_MAX_GAME_DATA_BYTES` (`1024` bytes no Massive e `4096` bytes no Coop por padrão): `[marcador][3][scope: 0=sala, 1=unicast][destino (string UserId em v1 ou ushort SlotId em v2)][payload]`. As mensagens JSON de Poker Party são comprimidas com GZip e usam o byte `0x01` como prefixo antes dos dados comprimidos.
4. **Limites de proteção no cliente:**
   - Envie `ClientHello` imediatamente após conectar (`HandshakeTimeoutSeconds = 5s`, caso contrário o servidor desconecta).
   - Mantenha a taxa de envio abaixo de `MaxPacketsPerSecondPerPeer` (`90` pacotes/s por padrão, ex.: enviar estado a 20–30 Hz em Co-op e 20 Hz em Massive); exceder o limite desconecta o peer.
5. **Ponte WebSocket para WebGL (`GET /ws/game`):**
   - Browsers em builds WebGL **não** permitem sockets UDP crus (LiteNetLib UDP funciona apenas em builds nativos). Para o WebGL entrar nas mesmas salas (`MatchRoom`), os servidores de jogo expõem a ponte WebSocket em `GET /ws/game` (ativada por padrão via `GAME_SERVER_ENABLE_WEBSOCKET_TRANSPORT=true`), passando pelo mesmo proxy HTTPS/WSS (`wss://`).
   - Após abrir o WebSocket, o cliente WebGL envia como primeiro frame binário o `connectionTicket` (ou handshake `0xD6`) dentro de `HandshakeTimeoutSeconds`; no protocolo `0xD6`, os frames seguintes permanecem criptografados com AES-256-GCM. Assim, jogadores WebGL e Desktop podem usar a mesma partida.
   - *(Evolução futura planejada: suporte opcional a WebRTC `DataChannel` não-ordenado para tráfego estilo UDP no browser sem head-of-line blocking de TCP).*

## Catálogo e progressão

O modelo de dados inclui:

- `Games`: catálogo com slug único e estados draft, publicado e arquivado. Arquivar preserva o histórico.
- `GamePlayerProgress`: progresso agregado com nível, experiência, partidas e tempo jogado; há no máximo um registro por jogador/jogo.
- `GameSessions`: sessão identificada por UUID, com período, pontuação, resultado e experiência concedida. O UUID permite detectar reenvios; o futuro endpoint ainda deverá tratar a repetição de modo idempotente.
- `GameAchievements` e `UserAchievementProgress`: definições de conquistas por jogo e o progresso/desbloqueio de cada usuário.

Esta entrega prepara as tabelas e migrations, mas ainda não expõe endpoints administrativos para cadastrar jogos nem endpoints para receber resultados dos servidores de jogo. Uma sessão requer que o progresso do jogador para aquele jogo já exista. Esses resultados não devem ser aceitos diretamente do cliente do jogador; a próxima integração precisa autenticar os servidores e atualizar sessão e progresso de forma transacional e idempotente.

Para criar as tabelas em um banco local que já tenha as migrations de autenticação:

```powershell
dotnet ef database update --project .\src\Plataforma.Database\Plataforma.Database.csproj --startup-project .\src\Plataforma.AuthApi\Plataforma.AuthApi.csproj --context Plataforma.Database.PlatformDbContext
```

## Documentação das APIs

Uma referência interativa única (Scalar), servida pela Auth API em **`/api/docs`**, cobre todas as APIs do projeto — escolha no seletor do topo:

| Documento | Origem | OpenAPI |
| --- | --- | --- |
| Auth API | gerado do código | `/api/openapi/v1.json` |
| Massive Server | gerado do código; a Auth API busca na rede interna | `/api/openapi/services/massive.json` |
| Coop Server | gerado do código; idem | `/api/openapi/services/coop.json` |
| Portal web (BFF Next.js) | escrito à mão em `src/Plataforma.AuthApi/ApiDocs/portal-bff.openapi.json` | `/api/openapi/services/portal.json` |

- Local: `http://localhost:${AUTH_API_PORT}/api/docs`. Produção: no subdomínio da Auth API.
- Liga sozinha em `Development`. No Docker e em produção, `API_DOCS_ENABLED=true` liga nos três serviços .NET; recrie `auth-api`, `massive-server` e `coop-server`. Deixe desligado quando não estiver usando: a referência lista todas as rotas, inclusive as de admin (que continuam exigindo token de admin).
- O "Testar" de cada documento chama o endereço público do serviço: `API_DOCS_MASSIVE_PUBLIC_URL`, `API_DOCS_COOP_PUBLIC_URL` e `API_DOCS_PORTAL_PUBLIC_URL` (padrão: as portas locais).
- Para rotas protegidas, faça `POST /api/auth/login` e cole o `accessToken` em *Authorize*; o token vale para todos os serviços. Valores monetários estão em centavos; erros seguem `application/problem+json`, com a mensagem em `detail`.
- Rotas novas nos serviços .NET entram sozinhas (use `WithName`, `WithTags` e `WithSummary`). Rotas novas do portal em `src/app/api` precisam ser acrescentadas ao JSON do BFF.

## Carteira, itens e pagamentos Pix (Woovi)

Cada jogador tem uma **carteira em reais**:

- O saldo entra por recarga via Pix ([Woovi](https://developers.woovi.com)) e é usado para comprar jogos e itens.
- Itens podem ser vendidos para outros jogadores, com taxa de 15% para a plataforma.
- O saldo pode ser sacado via Pix.

O portal mostra tudo em `/carteira`: saldo, valor do inventário, mercado, extrato e saques.

**Modelo de dados:**

| Tabela | Conteúdo |
|---|---|
| `Wallets` | Saldo por jogador. Uma restrição `CHECK` no banco impede saldo negativo. |
| `WalletTransactions` | Extrato imutável: valor com sinal, saldo resultante, taxa e chave de idempotência única. |
| `WalletDeposits` / `WalletWithdrawals` | Recargas e saques via Pix e seus estados. |
| `GameItems` / `GameItemPriceHistory` | Catálogo de itens com preço de lançamento (loja), tiragem (`MaxSupply`), unidades já vendidas pela loja e **cotação** (`MarketPriceCents`). Cada mudança de cotação grava um ponto no histórico, que alimenta o gráfico e a variação de 7 dias. |
| `UserInventoryItems` | Cada unidade de item de um jogador (uma linha por cópia, para poder mudar de dono). |
| `MarketListings` | Anúncios entre jogadores. |
| `PaymentWebhookEvents` | Eventos da Woovi já processados, para que reenvios não sejam aplicados duas vezes. |

**Oferta e demanda:**

- **Oferta:** a loja vende cada item pelo preço de lançamento até a tiragem esgotar. O estoque é reservado com um `UPDATE` condicional na mesma transação do débito, então nunca passa do limite. Depois de esgotado, o item só existe no mercado entre jogadores.
- **Cotação:** é a **mediana das últimas 10 vendas entre jogadores nos últimos 7 dias** (`WALLET_MARKET_QUOTE_*`). A mediana ignora vendas isoladas a preços absurdos. Antes da primeira venda, a cotação é o preço de lançamento.
- **Uso da cotação:** avalia o inventário e define a faixa de preço permitida nos anúncios.
- **Preço de lançamento:** depois que o mercado começa, alterar esse preço muda só a loja, não a cotação.

**Regras de consistência:**

- Todo movimento de saldo passa pelo `WalletLedger`, dentro de uma transação, junto com o que ele paga (jogo liberado, item transferido). Se uma parte falha, nada é gravado.
- Débitos usam um `UPDATE` condicional (`saldo >= valor`). Duas compras simultâneas não conseguem gastar o mesmo saldo.
- A venda no mercado debita o comprador, credita o vendedor com o valor menos a taxa e transfere o item em uma única transação. Só um comprador consegue tirar o anúncio do estado `Active`.
- O saldo só entra com o webhook `OPENPIX:CHARGE_COMPLETED` **assinado** (RSA-SHA256 sobre o corpo bruto, chaves publicadas pela Woovi) ou com a **conferência direta na Woovi**, e com o valor igual ao da recarga. O navegador nunca confirma pagamento.
- **Conferência sem webhook:** a cada `WOOVI_RECONCILE_INTERVAL_SECONDS` (padrão 15 s; `0` desliga) a API consulta `GET /api/v1/charge/{correlationID}` das recargas `Pending`/`Expired` das últimas 24 h e aplica `COMPLETED`/`EXPIRED` pelo mesmo caminho do webhook, com a mesma chave anti-duplicidade. Assim a recarga muda de estado mesmo se o webhook atrasar, se perder ou não estiver cadastrado (por exemplo, em desenvolvimento sem o relay), e nunca é creditada duas vezes.
- Os preços com desconto usam a mesma conta inteira no portal e na API, então o valor exibido é exatamente o debitado.

**Antifraude (depósito + mercado + saque é um caminho clássico de lavagem):**

- O preço de um anúncio fica entre 50% e 300% do valor de referência (configurável).
- Há limites por saque e por dia.
- **Os saques exigem a 2FA** (`WALLET_WITHDRAWALS_REQUIRE_TWO_FACTOR=true`): a conta precisa estar com a autenticação em 2 etapas ativa e o pedido leva o código atual do aplicativo (`twoFactorCode`). Sem 2FA a API responde `403` com `twoFactorSetupRequired`; código errado responde `400` com `twoFactorCodeInvalid` e conta para o bloqueio da conta. Assim, só a senha não tira dinheiro da carteira.
- **Os saques exigem aprovação de um administrador** (`WALLET_WITHDRAWALS_REQUIRE_APPROVAL=true`). O valor fica reservado ao pedir. A tela de revisão mostra quanto o jogador depositou e vendeu nos últimos 30 dias.
- Se a Woovi recusar o pagamento, o valor volta para a carteira. Se ela não responder (timeout), o saque fica em `RequiresReview` **sem devolver**, porque o Pix pode ter saído. Confira no painel da Woovi antes de agir.

### Configurar

1. Crie o AppID no sandbox ([app.woovi-sandbox.com](https://app.woovi-sandbox.com), **Administrador > API/Plugins**) e coloque em `WOOVI_APP_ID` no `.env`. Mantenha `WOOVI_BASE_URL=https://api.woovi-sandbox.com` e `WOOVI_EXPECTED_ENVIRONMENT=TESTING`.
2. Cadastre o webhook na Woovi: `https://plataforma.crefeed.com.br/api/payments/woovi/webhook`. O portal expõe o mesmo caminho da Auth API e repassa o corpo e o header `x-webhook-signature` sem alterar; a Auth API valida a assinatura. Também funciona direto na Auth API (`https://<dominio-da-auth-api>/api/payments/woovi/webhook`), se ela tiver domínio público. Não use `/api/platform/...`: esse proxy exige sessão de usuário e responde `401` à Woovi. Selecione os eventos:
   - `OPENPIX:CHARGE_COMPLETED`
   - `OPENPIX:CHARGE_EXPIRED`
   - `PIX_TRANSACTION_REFUND_SENT_CONFIRMED`
   - `OPENPIX:MOVEMENT_CONFIRMED`
   - `OPENPIX:MOVEMENT_FAILED`
   - `OPENPIX:MOVEMENT_REMOVED`

   Em desenvolvimento local, use um túnel HTTPS (por exemplo, `cloudflared tunnel --url http://localhost:5000`).
3. **Saques:** a função de pagamentos (Pix de saída) precisa ser liberada pelo suporte da Woovi na sua conta, e a conta precisa ter saldo. A documentação não informa se ela funciona no sandbox.
4. **Administrador:** dê o papel `Admin` a uma conta para aprovar saques e alterar valores de itens. O papel é verificado no banco a cada chamada, então removê-lo vale na hora.

   ```sql
   INSERT INTO AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp)
   SELECT UUID(), 'Admin', 'ADMIN', UUID() FROM DUAL WHERE NOT EXISTS (SELECT 1 FROM AspNetRoles WHERE NormalizedName = 'ADMIN');
   INSERT INTO AspNetUserRoles (UserId, RoleId)
   SELECT u.Id, r.Id FROM AspNetUsers u, AspNetRoles r WHERE u.NormalizedEmail = 'ADMIN@SEUDOMINIO.COM' AND r.NormalizedName = 'ADMIN';
   ```

**Pagamento dos saques (`WALLET_PAYOUT_MODE`):**

- `Manual` (padrão): o administrador faz o Pix no painel da Woovi e marca o saque como pago em `http://localhost:3000/admin/saques`. O código E2E do Pix é opcional. O saldo já foi reservado no pedido.
- `Woovi`: a aprovação envia o Pix pela API de pagamentos da Woovi, que precisa ser liberada pelo suporte da Woovi.

**Relay de webhook em desenvolvimento:** a Woovi não alcança `localhost`. Cadastre o webhook no [webhook.site](https://webhook.site), coloque a URL em `WOOVI_WEBHOOK_RELAY_URL` no `.env` e rode `python3 tools/woovi-webhook-relay.py`. O relay repassa cada requisição para a API local com a assinatura original, e a API continua validando. Use só no sandbox, porque o webhook.site é público e o payload traz nome e CPF de quem pagou.

**Rotas de administração** (a tela `/admin/saques` usa as de saque):

- `GET /api/admin/wallet/withdrawals?status=PendingApproval`
- `POST /api/admin/wallet/withdrawals/{id}/approve`
- `POST /api/admin/wallet/withdrawals/{id}/reject` com `{ "reason": "..." }`
- `PUT /api/admin/items/{slug}/price` com `{ "priceCents": 2500 }`

**Para produção:** troque juntos o AppID de produção, `WOOVI_BASE_URL=https://api.woovi.com` e `WOOVI_EXPECTED_ENVIRONMENT=PRODUCTION`. Acompanhe com regularidade as recargas e os saques em `RequiresReview`. Antes de abrir o saque ao público, valide com o jurídico as obrigações de guardar e transferir dinheiro de usuários.

**Testes:** `dotnet test tests/Plataforma.AuthApi.Tests` roda em SQLite. Para rodar contra o MySQL real (cria e apaga bancos temporários `ptest_*`), defina `PLATFORM_TEST_MYSQL="Server=127.0.0.1;Port=3306;User ID=root;Password=..."`.

## Rotas de autenticação

- `POST /api/auth/register` — cria conta com e-mail e senha de pelo menos 12 caracteres.
- `POST /api/auth/login` — valida a senha e emite access token e refresh token.
- `POST /api/auth/refresh` — rotaciona o refresh token; cada token só pode ser usado uma vez.
- `POST /api/auth/logout` — revoga a família de refresh tokens.
- `POST /api/auth/forgot-password` — solicita um link de redefinição por e-mail; a resposta é genérica para não revelar se a conta existe.
- `POST /api/auth/reset-password` — valida o token recebido, define a nova senha e revoga os refresh tokens da conta. O link expira em 30 minutos; access tokens emitidos anteriormente continuam válidos até expirarem (15 minutos por padrão).
- `GET /api/auth/me` — retorna a conta associada a um access token Bearer válido.

Refresh tokens são aleatórios, armazenados somente como hash SHA-256 e rotacionados em transação. Reutilização detectada revoga a família. O logout impede novas renovações, mas um access token JWT já emitido continua válido até expirar.

### Autenticação em 2 etapas (2FA)

Opcional por conta, com aplicativo autenticador (TOTP de 6 dígitos: Google Authenticator, Microsoft Authenticator, Authy) e 10 códigos de recuperação de uso único. Usa o armazenamento do ASP.NET Identity (`AspNetUsers.TwoFactorEnabled` e `AspNetUserTokens`); não há migration. No portal: **Perfil → Autenticação em 2 Etapas (2FA)**.

- `GET /api/auth/2fa` — se está ativa e quantos códigos de recuperação restam.
- `POST /api/auth/2fa/setup` — gera uma chave nova e o QR code (`qrCodeDataUri`). A 2FA continua desligada até a confirmação.
- `POST /api/auth/2fa/enable` com `{ "code": "123456" }` — confirma o código, liga a 2FA e devolve os códigos de recuperação (mostrados uma única vez).
- `POST /api/auth/2fa/recovery-codes` com `{ "code": "123456" }` — troca todos os códigos de recuperação.
- `POST /api/auth/2fa/disable` com a senha e `code` ou `recoveryCode` — desliga e descarta a chave.

**Login com 2FA ativa:** `POST /api/auth/login` com a senha certa responde `401` com `twoFactorRequired: true`, `challengeToken` e `challengeExpiresInSeconds` (300), sem tokens. O cliente envia `POST /api/auth/login/2fa` com `{ "challengeToken": "...", "code": "123456" }` (ou `recoveryCode`) e recebe os mesmos tokens do login normal. O desafio é cifrado com Data Protection, vale 5 minutos e deixa de valer se a senha mudar. Código errado conta para o bloqueio da conta (5 tentativas, 15 minutos), igual à senha. Redefinir a senha não desliga a 2FA. No portal, o desafio fica no cookie `HttpOnly` `platform_2fa_challenge` e nunca chega ao JavaScript da página. O nome mostrado no aplicativo vem de `TwoFactor:Issuer` (padrão `ON FIRE`).

> **Clientes:** o launcher (tela "Verificação em 2 etapas" depois da senha) e a janela de login de desenvolvimento do Unity (`Poker Party/Platform Login...`) fazem o segundo passo, com código do aplicativo ou de recuperação. O jogo desktop recebe a sessão do launcher e o WebGL usa a sessão do portal (`/api/auth/game-token`), então nenhum deles pede o código de novo. Clientes antigos recebem `401` com o título `Two-factor authentication required.`.

## Frontend Next.js

O protótipo em `web/plataforma-web` usa Next.js App Router e React. O Next age como Backend for Frontend para a Auth API: tokens ficam em cookies `HttpOnly`, e o browser não precisa acessar a API de identidade diretamente nem armazenar JWT no `localStorage`.

Na tela de login, “Esqueceu sua senha?” abre um modal para solicitar o link por e-mail. O link leva à página `/redefinir-senha`, onde o token expira em 30 minutos.

Com a Auth API ativa na porta `5000`, abra outro terminal PowerShell:

```powershell
Set-Location .\web\plataforma-web
npm ci
npm run dev
```

Abra `http://localhost:3000` para criar uma conta, entrar e consultar o perfil. `AUTH_API_BASE_URL` é lida somente pelo servidor Next e pode apontar para outra URL se a API estiver em endereço diferente. Em produção, use HTTPS para que os cookies sejam enviados com o atributo `Secure`.

## Loja demonstrativa

`http://localhost:3000/loja` apresenta o catálogo com busca, filtros por gênero e uma sacola no navegador. Jogos gratuitos são liberados direto no checkout; jogos pagos são debitados do saldo da carteira (veja [Carteira, itens e pagamentos Pix](#carteira-itens-e-pagamentos-pix-woovi)).

A logo temporária está em `web/plataforma-web/public/logo_teste.svg`; ela é usada nos cabeçalhos e como favicon. Substitua esse arquivo pela logo oficial quando estiver disponível.

As páginas `http://localhost:3000/jogos/{slug}` demonstram a experiência de jogo. Dash & Crash e Poker Party consultam a biblioteca da API e solicitam links temporários para os builds; os outros títulos ainda usam dados locais de demonstração.

## Propriedade e entrega segura de builds

A migration `AddGameEntitlements` cria propriedade persistente e cadastra `dash-and-crash`. A API autenticada expõe `GET /api/library` e `GET /api/games/{slug}/access?platform=windows|webgl`; `GET /api/launcher/{platform}/access` é público para baixar o launcher antes do login. O acesso aos builds de jogo verifica o entitlement. Quando o artefato está configurado, a API emite uma URL temporária HMAC-SHA256 da Bunny CDN. O modo sandbox concede o jogo de teste sob demanda a cada conta autenticada, sem checkout, saldo ou compra simulada.

Para validar localmente, copie os campos de entrega para `.env` e use `GAME_DELIVERY_SANDBOX_TEST_MODE_ENABLED=true` somente no ambiente local de teste. Em produção o valor deve permanecer `false`. Configure Token Authentication na Pull Zone e guarde sua chave em `BUNNY_CDN_TOKEN_AUTH_KEY`; configure também `BUNNY_CDN_BASE_URL` com a URL HTTPS da Pull Zone. Os instaladores publicados diretamente na pasta `Plataform-Build/` são `Plataforma_laucher.exe`, `Plataforma_laucher_macos_x64.pkg`, `Plataforma_laucher_macos_arm64.pkg` e `Plataforma_laucher_linux_x64.AppImage`; configure os caminhos correspondentes em `PLATFORM_LAUNCHER_WINDOWS_OBJECT_PATH`, `PLATFORM_LAUNCHER_MACOS_X64_OBJECT_PATH`, `PLATFORM_LAUNCHER_MACOS_ARM64_OBJECT_PATH` e `PLATFORM_LAUNCHER_LINUX_X64_OBJECT_PATH`. `PLATFORM_LAUNCHER_UPDATES_DIRECTORY_PATH` aponta para `Plataform-Build/updates`, raiz dos feeds Velopack. O limite `GAME_DELIVERY_LAUNCHER_UPDATE_TOKEN_LIFETIME_SECONDS` controla os links assinados dos feeds e pacotes (60 a 3600 segundos). `DASH_AND_CRASH_WINDOWS_OBJECT_PATH` e `POKER_PARTY_WINDOWS_OBJECT_PATH` recebem o caminho do ZIP da respectiva build Windows; `DASH_AND_CRASH_WEBGL_DIRECTORY_PATH` e `POKER_PARTY_WEBGL_DIRECTORY_PATH` recebem o prefixo Bunny CDN da pasta WebGL publicada, e `DASH_AND_CRASH_WEBGL_ENTRY_POINT` / `POKER_PARTY_WEBGL_ENTRY_POINT` normalmente ficam como `index.html`. Publique o conteúdo completo da pasta WebGL (incluindo `Build/` e `TemplateData/`) sob esse prefixo. Caminhos vazios mantêm a opção correspondente indisponível. A migração `AddPokerPartyCatalogEntry` publica `poker-party` no catálogo, atribuído à Vertex Lab Studio, a mesma produtora de Dash & Crash.

Essas configurações são entregues somente à Auth API via Docker Compose. O portal separa “Jogar no PC” de “Baixar instalador”: o primeiro abre `playlab://game/{slug}` e, se necessário, o launcher baixa o ZIP do jogo após validar a licença; a área de downloads oferece instaladores Windows x64, macOS Intel, macOS Apple Silicon e Linux x64. O launcher instalado verifica o canal do seu sistema, baixa deltas quando disponíveis e reinicia apenas o próprio launcher para aplicar a atualização. Os feeds ficam em subpastas `updates/{canal}` e são servidos por `GET /api/launcher/updates/{channel}/{assetName}`, que permite somente os canais e nomes de assets Velopack esperados e redireciona para um link Bunny temporário. Os builds iniciais macOS não são assinados/notarizados e são apenas para teste. Se não houver build Windows publicada, o portal informa isso e mantém WebGL disponível quando configurado. Depois da instalação, a pessoa inicia o jogo pelo launcher, sem execução automática. Se o arquivo do jogo contiver mais de um executável além dos auxiliares conhecidos do Unity, a pessoa escolhe qual iniciar. O launcher e o portal recebem links CDN curtos, nunca a chave HMAC ou credenciais S3. Como o Bunny Storage é a origem da Pull Zone, as credenciais de Storage são necessárias somente no processo protegido de publicação/upload, nunca no cliente nem no repositório. As rotas e exemplos de chamadas estão em [GameDelivery.http](./src/Plataforma.AuthApi/GameDelivery.http).

## Chat entre amigos

O dashboard autenticado oferece um painel de conversa direta 1:1. Somente amizades aceitas podem abrir conversas; mensagens de texto de até 2000 caracteres são persistidas em `FriendMessages`. O histórico usa páginas de até 100 mensagens (`GET /api/chat/conversations/{friendUserId}/messages?page=1&pageSize=50`).

O hub SignalR fica em `/api/chat/hub`. O frontend usa Long Polling pelo proxy Next (`/api/platform/chat/hub`) para manter os JWTs em cookies `HttpOnly`, sem expor tokens ao JavaScript. O hub valida a amizade ao entrar e novamente ao enviar cada mensagem. A migration `AddFriendChatMessages` é aplicada pelo serviço `migrations` no Compose; para executar manualmente, use `dotnet ef database update` conforme a seção de catálogo.

## Limitações antes de produção

Esta primeira etapa não implementa confirmação de e-mail nem um proxy TLS embutido na composição (o proxy HTTPS deve ficar na borda, ex.: CyberPanel/OpenLiteSpeed). O matchmaking é de instância única e volátil. O protocolo UDP v1 (`0xD5`) não possui criptografia de aplicação; antes de expor a porta UDP ao público geral, migre os clientes para o protocolo v2 (`0xD6` AES-256-GCM + anti-replay) e ative `GAME_SERVER_REQUIRE_ENCRYPTED_UDP=true` com `GAME_SERVER_ENABLE_LEGACY_PING=false`. Em produção, use HTTPS para login e matchmaking, proxy com certificados válidos, firewall restritivo, gestão segura de segredos e armazenamento distribuído se houver múltiplas réplicas. Credenciais de banco que já tenham sido expostas devem ser rotacionadas antes de staging.

O provider MySQL selecionado é `MySql.EntityFrameworkCore` 10.0.12, que suporta EF Core 10; sua licença NuGet é `GPL-2.0-only WITH Universal-FOSS-exception-1.0`. Revise a licença para o modelo de distribuição pretendido antes de um lançamento comercial.
