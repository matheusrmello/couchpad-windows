# Checklist de validação — CouchPad 1.0.38

- Data: 2026-12-01
- Versão: `1.0.38` (tag anotada `v1.0.38` → commit `ba9ecb9`; produto instalado `1.0.38+90ffb7e4edf792b0817e4fc0299a9896782a919e`)
- Local persistente: `C:\Users\Usuario\OpenBot\Shared\couchpad\test-checklist-1.0.38.md`
- Base: `docs/validation-queue.md`, `docs/p4-hardware-matrix.md`, `docs/p6-recovery-matrix.md`, `docs/ui-a11y-checklist.md`, `docs/install-validation.md`, `docs/p4-1.0.38-validation-2026-11-30.md` e `docs/p4-1.0.35-brief-validacao-2026-11-30.md` (tag `v1.0.38`).
- Estado: 1.0.38 validada em campo e retida, não publicada. O gate final independente foi executado no HEAD `bd80f2b` (branch `fix/1.0.38-hardening`): 526 testes, 0/0 e smoke; resta o aceite e a decisão de publicação.
- Regra: uma etapa por vez, com evidência registrada antes da próxima; parar em falha de rollback, tela preta, watchdog que não restaura ou journal órfão.

## Legenda de exigência

| Código | Significado |
|---|---|
| **A** | Automatizado; roda sem hardware |
| **M** | Exige a máquina, mas não TV/controle (instalação, arquivos, bandeja) |
| **U** | Exige o usuário (controle físico, leitor de tela, decisão visual) |
| **TV** | Exige usuário + TV/cabo/entrada HDMI; escrita real de display/áudio |

## 0. Pré-condições e segurança

- [ ] **U** Usuário presente, ciente de que haverá escrita real de display/áudio.
- [ ] **TV** AOC e TV conectados; TV com cabo/entrada que suporte 4K60 quando o cenário pedir 4K.
- [ ] **M** App fechado, journal (`%LOCALAPPDATA%\CouchPad\state\session.json`) ausente e sem tarefa de recuperação pendente.
- [ ] **TV** Baseline registrado: AOC primário `1920x1080@120`/96 dpi; TV `3840x2160@60` (escala de campo 350%/336 dpi); áudio no AOC nos três papéis.
- [ ] **U** Controle 8BitDo Ultimate 2 disponível e receptor conectado.
- [ ] **M** Backup de `settings.json` e dos perfis antes de qualquer escrita.
- [ ] **TV** Se o rollback falhar, parar imediatamente e não tentar “corrigir” com outra escrita.

## 1. Gate automatizado

### 1.1 Baseline da tag — executado em 2026-12-01

| Item | Resultado | Observação |
|---|---|---|
| Build Debug | **0 avisos / 0 erros**, exit 0 | 1.0.38 em `ba9ecb9` |
| Build Release | **0 avisos / 0 erros**, exit 0 | 1.0.38 em `ba9ecb9` |
| Testes Debug | **504 aprovados** (81 App + 423 Core), 0 falhas | baseline da tag |
| Testes Release | **504 aprovados** (81 App + 423 Core), 0 falhas | baseline da tag |
| Smoke Debug | **1020×780**, pt/en, título `CouchPad`, exit 0 | `initial=En` nesta máquina |
| Smoke Release | **1020×780**, pt/en, título `CouchPad`, exit 0 | `initial=En` nesta máquina |

O baseline foi medido no worktree da 1.0.38 que foi apagado pelo cleanup do `%TEMP%`; os logs originais podem ter sido removidos.

### 1.2 Gate final — HEAD `bd80f2b`, executado em 2026-12-01

Branch `fix/1.0.38-hardening`, worktree `C:\Users\Usuario\OpenBot\Shared\worktrees\couchpad-1.0.38-integration`, sobre `ce2a4cd` (que já tinha 523 testes) e `v1.0.38` (`ba9ecb9`). SDK 10.0.403 em `C:\Users\Usuario\OpenBot\Shared\tools\dotnet10\dotnet.exe`. Logs em `C:\Users\Usuario\OpenBot\Shared\couchpad\gate-bd80f2b\`.

| Item | Resultado | Evidência |
|---|---|---|
| Build Debug | **0 avisos / 0 erros**, exit 0 | `build-debug.log` |
| Build Release | **0 avisos / 0 erros**, exit 0 | `build-release.log` |
| Testes Debug | **526 aprovados** (85 App + 441 Core), 0 falhas, 0 ignorados | `test-debug.log` |
| Testes Release | **526 aprovados** (85 App + 441 Core), 0 falhas, 0 ignorados | `test-release.log` |
| Smoke Debug | **1020×780**, pt/en, título `CouchPad`, exit 0 | `smoke-debug.log` |
| Smoke Release | **1020×780**, pt/en, título `CouchPad`, exit 0 | `smoke-release.log` |
| i18n | **243/243 chaves**, diferença 0 entre pt-BR e inglês | contagem nos dois JSON |
| `git status` | limpo; `git diff --check` sem erros | worktree |

- [x] **A** Build Debug e Release com 0 avisos/0 erros.
- [x] **A** `dotnet test` em Debug e Release; 526 em cada (85 App + 441 Core), 0 falhas.
- [x] **A** Smoke 1020×780 em pt-BR e inglês nas duas configurações; exit 0.
- [x] **A** Paridade i18n: 243 chaves em cada catálogo, conjuntos idênticos.
- [x] **A** `git status` limpo; `git diff --check` limpo.

O resultado confere com a referência do lead (526 = 441 Core + 85 App); o gate foi reexecutado de forma independente. O HEAD anterior `ce2a4cd` tinha 523; `bd80f2b` acrescenta três testes.

```powershell
$dotnet = "C:\Users\Usuario\OpenBot\Shared\tools\dotnet10\dotnet.exe"

& $dotnet build CouchPad.slnx -c Debug
& $dotnet build CouchPad.slnx -c Release
& $dotnet test CouchPad.slnx -c Debug --no-build
& $dotnet test CouchPad.slnx -c Release --no-build
& $dotnet src\CouchPad.App\bin\Debug\net10.0\CouchPad.dll --smoke
& $dotnet src\CouchPad.App\bin\Release\net10.0\CouchPad.dll --smoke
```

## 2. Instalação e upgrade

- [ ] **U** Instalar `CouchPad-Setup-1.0.38-win-x64.exe` em conta padrão, sem elevação (máquina + usuário).
  - Esperado: exit 0; App e rescue `1.0.38.0`; Product version `1.0.38+90ffb7e4edf792b0817e4fc0299a9896782a919e`; tarefas `CouchPad-Autostart-*` e `CouchPad-Rescue-*` em `Ready`.
  - Evidência: `install-record-1.0.38.txt`, `Get-FileHash`, janela Sobre, `schtasks /Query`.
- [ ] **M** Conferir bytes e SHA-256 do instalador.
  - Esperado: 84.352.473 bytes; SHA-256 `4AC4D5AB7B9707BECED784D9CF1158734960E6D01B7DA8BC7FB9681AC90460EE`.
- [ ] **M** Preservação de `settings.json` e perfis no upgrade 1.0.37 → 1.0.38.
  - Esperado: hash preservado antes/depois; perfis existentes aparecem; journal ausente.
- [ ] **M** Reinstalação sobre a mesma versão e desinstalação.
  - Esperado: dados por usuário preservados (D066); tarefas removidas ao desinstalar; sem resíduo de App/rescue/atalho.
- [ ] **U** Abrir após instalar e conferir ausência de banner de recuperação, de journal órfão e de tarefas duplicadas.
- [ ] **U** Testar o caminho de retorno: sair pela bandeja, desinstalar e reinstalar o pacote anterior disponível, preservando os baselines.

A §1 de `p4-1.0.38-validation-2026-11-30.md` registra instalação aprovada em campo; repetir no aceite final. O roteiro genérico está em `docs/install-validation.md`.

## 3. Display

### 3.1 Lista de resoluções, refresh e escala

- [ ] **TV** Abrir o seletor de resolução da TV.
  - Esperado: exatamente `Automático`, `3840×2160`, `1920×1080`; ausentes 1280×720, 2560×1440, 2560×1080 e 1920×1200 (D091).
- [ ] **TV** Selecionar 1080p e conferir os refreshes anunciados.
  - Esperado: 60, 59, 50, 30, 29, 25, 24 e 23 Hz; **120 Hz só aparece se a TV anunciar**. A ausência de 120 Hz não é falha quando a TV não anuncia.
- [ ] **TV** Selecionar 4K e conferir refreshes e escalas.
  - Esperado: refreshes anunciados; escala 100–300%, incluindo 225, 250 e 300.
- [ ] **TV** Selecionar 1080p e conferir escala.
  - Esperado: 100–200% (sem 225/250/300).
- [ ] **TV** Testar perfis legados com resolução removida: 2560×1080/100 e 2560×1440/225.
  - Esperado: a UI abre em `Automático`, preserva a escala (100 e 225), **não regrava** `settings.json` e **não aplica** sozinha; ao ativar, usa o modo corrente da TV (pode ser 4K60).
  - Limite conhecido: com o Automático caindo em 4K60, o clamp de 200% não é exercitado.

### 3.2 Ativação 1080p com controle físico

- [ ] **TV** Perfil `1920×1080 / 60 Hz / 100%`; conectar o controle físico.
  - Esperado: topologia `TvOnly`; modo `1920x1080@60`; escala efetiva 100% (~96 dpi); áudio Samsung nos três papéis; journal `active`; sem rollback espúrio.
  - Evidência: imagem na TV, card de automação, `session.json`, `%LOCALAPPDATA%\CouchPad\logs\display-diagnostics.log` com `mode-result 1920x1080@60` e `scale-apply percent=100 effective=100 via="device-info"`.

### 3.3 Ativação 4K60 com controle físico

- [ ] **TV** Perfil `3840×2160 / 60 Hz / 225%` (ou 200%).
  - Esperado: `TvOnly`; modo `3840x2160@60`; escala pelo source (`device-info`), 225% ≈ 216 dpi ou 200% ≈ 192 dpi; áudio Samsung.
  - Pré-condição: TV e cabo suportam 4K60; entrada HDMI 2.0/“Entrada de Sinal Plus” quando aplicável.
- [ ] **TV** Conferir que a UI mantém resolução, Hz e escala durante e após a sessão.
- [ ] **TV** Testar 4K com escala 250/300% e confirmar aplicar ou `scale-clamped`, nunca assumir em silêncio.
- [ ] **TV** Conferir que a leitura -3 inválida cai para a escrita -4 e confirma por device-info ou GDI; sem confirmação, esperar `scale-unverified` (follow-up #3/1.0.37).

### 3.4 Desativação e restore

- [ ] **TV** Desconectar o controle (ou desligar).
  - Esperado: retorno ao AOC `1920x1080@120`/96 dpi; áudio anterior nos três papéis; journal limpo; sem `session.json`.
- [ ] **TV** Power-cycle da TV durante a sessão.
  - Esperado: áudio migra para o AOC e volta; app não escreve display/áudio por conta própria; sessão permanece consistente.
- [ ] **TV** Reconectar/desconectar duas vezes seguidas; conferir que não sobra topologia TV-only nem áudio na TV.
- [ ] **M** Conferir `session.json` ausente após restore e que a próxima ativação não bloqueia por journal `active`.
- [ ] **TV** Observar se o restore tolera leitura atrasada do CCD; a correção em branch separado será validada após integração.

### 3.5 Falha de modo, escala e rollback

- [ ] **TV** Forçar um modo **listado** que a TV recusa (ex.: `3840×2160@60` em link HDMI 1.4, se o Windows listar o modo). Não usar 2560×1080: essa resolução saiu do seletor na 1.0.38.
  - Esperado: mensagem localizada e acionável em pt-BR, sem texto técnico em inglês; rollback para o baseline AOC/TV; sem tela preta; journal limpo ou recuperável.
- [ ] **TV** Forçar falha de escala (driver recusa -3/-4).
  - Esperado: fallback por registro quando previsto; `scale-unverified` quando não houver confirmação independente; nunca escrever escala no source do AOC; não assumir alvo sem confirmação.
- [ ] **TV** Conferir rollback de topologia, modo e escala juntos: baseline AOC primário + TV secundária; áudio e volume/mudo anteriores.
- [ ] **TV** Confirmar que uma falha de verificação de topologia não reverte uma ativação válida e que o restore também tolera leitura atrasada.

### 3.6 Journal e recuperação de display

- [ ] **TV** Antes de aplicar: journal `pending` com baseline de display e áudio.
- [ ] **TV** Depois de aplicar e verificar: journal `active`.
- [ ] **TV** Depois de restaurar: journal ausente.
- [ ] **TV** Matar o App durante sessão ativa; reabrir e conferir que o rescue/recuperação assistida devolve o baseline e limpa o journal.
- [ ] **U** Observar o logoff/logon: sem journal órfão; a topologia TV-only gravada pode persistir no logon (limitação da 1.0.35) e o AOC pode ficar apagado até estender; registrar se a 1.0.38 mudou isso.

## 4. Áudio

- [ ] **TV** Ativar com a TV conectada; conferir Console, Multimídia e Comunicações no endpoint Samsung, com volume e mudo esperados.
- [ ] **TV** Desconectar; conferir os três papéis no AOC com o baseline exato (ID/nome, volume, mudo).
- [ ] **TV** Reconectar a TV para forçar GUID novo do endpoint; abrir o App.
  - Esperado: identidade resolvida por ID exato ativo, depois pelo primeiro token do nome e, por fim, pelo nome do display; ID e nome persistidos; permissões de escrita não revogadas; toggle não travado (1.0.31/1.0.32).
- [ ] **TV** Ambiguidade: dois endpoints ativos com o mesmo token (duas saídas Samsung).
  - Esperado: nenhuma escrita; seleção preservada; UI mostra saída indisponível e erro localizado `errors.audio.endpointUnavailable`; não escolher “no chute”.
- [ ] **TV** Endpoint ausente no início da ativação.
  - Esperado: falha antes de deixar estado parcial; display restaurado; mensagem localizada; journal consistente.
- [ ] **TV** Endpoint desaparece no meio da sessão (power-cycle/HDMI).
  - Esperado: sem travar o App; recuperação ou erro explícito; sem escrita em endpoint morto (`State = 4`).
- [ ] **TV** Testar som de teste no endpoint Samsung e confirmar audibilidade; não usar isso como prova de roteamento dos três papéis.

## 5. Gamepad

- [ ] **U** Conectar o 8BitDo Ultimate 2 (XInput, slot 0); conferir nome e estado no card.
- [ ] **U** Com atraso de ativação de 5 s: conectar, ver a contagem e cancelar desconectando durante a contagem; AOC deve permanecer normal.
- [ ] **U** Desconectar com atraso de desativação de 5 s; reconectar durante a contagem e confirmar que a desativação é cancelada.
- [ ] **U** Repetir conexão/desconexão após sleep/resume e após retirar/recolocar o receptor; conferir que o watcher reencontra o controle.
- [ ] **U** Testar um controle sem XInput: deve ficar fora do escopo, sem falso positivo (D050).
- [ ] **U** Confirmar que nenhum processo de terceiro é encerrado e que o launcher, se configurado, abre/fecha conforme a preferência.

## 6. UI e acessibilidade

- [ ] **M** Smoke/visual em 1020×780 (3 colunas), 780 (2) e 640 (1); janela mínima 640×640; sem corte de texto.
- [ ] **U** `Tab` na ordem visual; foco visível em botões, toggle, combo e links; `Enter`/`Espaço` ativam; `Esc` fecha Sobre/Galeria.
- [ ] **U** UIAutomation: nenhum controle focável sem nome; live regions em status, recuperação incerta, erro de display, autostart/launcher.
- [ ] **U** Bandeja: itens `Abrir`, `Ativar/Desativar`, `Sair` localizados; tooltip `app.name`.
- [ ] **U** Contraste AA dos tokens (texto normal ≥ 4,5:1; perigo ≥ 4,5:1); cor nunca é o único indicador.
- [ ] **M** i18n: pt-BR e inglês em paridade; nenhuma string visível fora dos catálogos; erros de display/áudio localizados.
- [ ] **U** Narrator/NVDA manual — pendente na P7a; testar menu nativo da bandeja e contagem regressiva (pode ser verbosa em 5 s).
- [ ] **U** Conferir pendências de a11y ainda abertas: títulos dos cards não expostos como peers de texto; `ComboBox` com `ToString()` técnico no `ValuePattern`; topo negativo em 1280×720.
- [ ] **U** Confirmar que `recoveryUncertain` bloqueia nova automação até reiniciar.
- [ ] **U** Durante `Applying`, o toggle de automação fica desabilitado; confirmar que ele volta a habilitar após `Active`/`Error` e que a saída pela bandeja ainda cancela o apply em andamento.

## 7. Bandeja, logon e rescue

- [ ] **U** Bandeja: abrir, ativar/desativar automação, sair; sem fechar o App por engano.
- [ ] **U** Autostart: tarefa por usuário `Ready`; logon abre o App pelo rescue; desativar remove a tarefa (máquina + usuário).
- [ ] **TV** Logon com perfil definido: reaplicar 1080p/100 ou 4K/225; conferir journal e áudio.
  - Limitação conhecida: topologia TV-only gravada pode voltar no logon e deixar o AOC apagado; o App não re-estende sem sessão. Registrar se a 1.0.38 alterou.
- [ ] **TV** Matar o App no meio da sessão ativa; o rescue/watchdog deve restaurar display e áudio em até 60 s e limpar o journal.
- [ ] **TV** Abrir com journal `active`; conferir banner, recuperação assistida e ausência de escrita dupla.
- [ ] **M** Instância única: tentar abrir duas cópias; a segunda deve entregar ao processo existente.
- [ ] **TV** Ao final: journal ausente, tarefas preservadas, áudio no AOC, AOC na resolução original.

## 8. Tabela de evidência

| ID | Item | Requer | Esperado | Evidência a anexar | Status |
|---|---|---|---|---|---|
| G1 | Build Debug/Release | A | 0 avisos, 0 erros | `gate-bd80f2b/build-*.log` | Aprovado 2026-12-01 (`bd80f2b`) |
| G2 | Testes Debug | A | 526 (85 App + 441 Core), 0 falhas | `gate-bd80f2b/test-debug.log` | Aprovado 2026-12-01 |
| G3 | Testes Release | A | 526 (85 App + 441 Core), 0 falhas | `gate-bd80f2b/test-release.log` | Aprovado 2026-12-01 |
| G4 | Smoke | A | 1020×780, pt/en, exit 0 | `gate-bd80f2b/smoke-*.log` | Aprovado 2026-12-01 |
| I1 | Instalação/upgrade | M/U | versão, tasks, settings | install record, hashes, Sobre | Campo 30/11; repetir |
| I2 | Reinstalação/desinstalação | M | dados preservados, sem resíduo | capturas + `schtasks` | Pendente |
| D1 | Dropdown 1080p/4K | TV | só Auto/1080p/4K | captura + EDID | Campo 30/11 |
| D2 | Refresh/escala por modo | TV | listas da TV; 1080p 100-200, 4K 100-300 | captura + log | Campo 30/11 |
| D3 | Ativação 1080p/100 | TV | 96 dpi, áudio Samsung, journal | imagem + log + `session.json` | Campo 30/11 |
| D4 | Ativação 4K60/225 | TV | 216 dpi, sem clamp indevido | imagem + log | Campo 30/11 |
| D5 | Perfis legados | TV | Auto, escala preservada, sem regravar | `settings.json` + UI | Campo 30/11 |
| D6 | Desativação/restore | TV | AOC + áudio anterior, journal limpo | imagem + log | 1.0.35/1.0.38; repetir |
| D7 | Falha de modo/rollback | TV | erro pt-BR, baseline, sem tela preta | imagem + log | 1.0.35; pendente 1.0.38 |
| D8 | Journal pending/active/limpo | TV | ciclo completo | `session.json` | Observado; repetir |
| A1 | Áudio 3 papéis + restore | TV | Samsung ↔ AOC exatos | captura + log | Campo 30/11 |
| A2 | GUID recriado/permissões | TV | re-ancorar sem travar toggle | settings + log | Pendente |
| A3 | Ambiguidade | TV | nenhuma escrita, erro localizado | captura + log | Pendente |
| A4 | Endpoint ausente | TV | falha limpa, display restaurado | log + journal | Pendente |
| P1 | Gamepad XInput/contagem/cancelamento | U | ativa/cancela/restaura | vídeo + log | Pendente |
| U1 | UI/a11y/teclado/UIA | U | ordem, foco, nomes, live regions | dump UIA + captura | P7a aceita; repetir |
| U2 | i18n 243 chaves | A | paridade, sem hardcode | JSON + teste | Verificado 2026-12-01 |
| U3 | Toggle durante Applying | U | desabilita e reabilita; saída cancela | vídeo + teste | Teste automatizado aprovado (`bd80f2b`); falta UI/hardware real |
| T1 | Bandeja/autostart/logon | M/U/TV | tarefas, reaplicação, sem órfão | Event Viewer + logs | P6/1.0.35; repetir |
| T2 | Rescue após kill | TV | baseline em ≤60 s, journal limpo | vídeo + log | P6; repetir |
| T3 | Instância única | M | segunda cópia entrega | log | Pendente |

## 9. Critérios de parada

Parar imediatamente, preservar journal/logs e reportar ao lead sem tentar “consertar” em produção se ocorrer qualquer item abaixo:

1. Rollback falhou ou o baseline não foi restaurado.
2. Tela preta, TV sem sinal ou AOC apagado sem recuperação.
3. Watchdog/rescue não restaurou display ou áudio.
4. Journal `active`/`pending` órfão ou inconsistente após restore.
5. Escala escrita no source do AOC ou modo aplicado em adaptador inativo.
6. Áudio permanece na TV após desativação, ou volume/mudo não voltam.
7. Permissões de escrita revogadas/toggle travado após reconexão da TV.
8. Mensagem técnica em inglês no meio da UI pt-BR.
9. Qualquer teste automatizado falhando ou warning novo no build.
10. O toggle ficar preso em desabilitado após `Active`/`Error` ou o apply não puder ser cancelado pela saída.

## 10. Divergências conhecidas

- `docs/validation-queue.md` na tag `v1.0.38` ainda descreve o candidato **1.0.33** e **463 testes** (75 App + 388 Core); o baseline da 1.0.38 é **504** (81 App + 423 Core) e o gate final integrado é **526** (85 App + 441 Core). O item 16 é histórico e precisa ser lido como 1.0.33, não como estado atual.
- `docs/ui-a11y-checklist.md` diz **232 chaves** i18n; os catálogos da 1.0.38 têm **243** em pt-BR e inglês, com conjuntos idênticos.
- O caminho de SDK documentado (`C:\Users\Usuario\Documents\couchpad\.build\dotnet-sdk\dotnet.exe`) não existe nesta máquina; o gate final usa o 10.0.403 portátil em `C:\Users\Usuario\OpenBot\Shared\tools\dotnet10`.
- As notas citam o gate da 1.0.38 no commit `90ffb7e`; a tag `v1.0.38` aponta para `ba9ecb9` (commit de docs). O baseline em `ba9ecb9` tem 504 testes; o gate final no HEAD `bd80f2b` tem 526, 0/0 e smoke (o `ce2a4cd` anterior tinha 523).
- O instalador registra Product version `1.0.38+90ffb7e...`, coerente com o build, mas diferente do commit da tag (docs-only).
- Divergência de escopo: o item 16 da fila fala em 6 etapas e cita 2560×1080 como falha de modo; na 1.0.38 essa resolução saiu do seletor (D091) e o checklist acima usa um modo listado que a TV recuse.

## 11. O que mudou em relação ao checklist anterior

- O arquivo saiu do worktree em `%TEMP%` (apagado no cleanup) para o caminho persistente em `OpenBot\Shared\couchpad`.
- O gate da tag foi registrado como **baseline** (504 testes, 0/0, smoke) e o gate final foi executado no HEAD `bd80f2b` com 526 testes (85 App + 441 Core), 0/0, smoke, i18n 243/243 e worktree limpo.
- Foram incorporadas as fontes `p4-hardware-matrix`, `p6-recovery-matrix` e `install-validation`, além das notas de campo da 1.0.38.
- As divergências conhecidas (fila 1.0.33/463, a11y 232/243, SDK ausente, `90ffb7e` × `ba9ecb9`) ficaram em seção própria.
- O item de UI agora cobre o toggle durante `Applying` e a reabilitação após `Active`/`Error`; o item de display cobre a convergência do restore.

## 12. Revisão independente dos fixes — HEAD `bd80f2b`

Veredito: **aprovar com ressalvas**. O gate passou (526 testes, 0/0, smoke) e as cinco ressalvas da rodada `ce2a4cd` foram fechadas ou aceitas com justificativa:

1. **Cancelamento durante o poll — fechada.** `Restore_cancelled_while_polling_exits_before_the_deadline_and_still_rolls_back` (`tests/CouchPad.Core.Tests/DisplayRestoreConvergenceTests.cs:260`) usa poll de 5 s, cancela aos 100 ms, prova retorno < 2 s e rollback para o baseline. O teste antigo de modo ainda pré-cancela (`:318`), mas o `WaitForPoll` compartilhado está coberto pelo teste de restore.
2. **`SyncAutomation` durante `Applying` — fechada.** `Syncing_settings_during_applying_keeps_automation_enabled` (`tests/CouchPad.App.Tests/MainWindowViewModelApplyingTests.cs:56`) muda o atraso, lê `coordinator.Settings.Enabled == true` e confirma um único apply de áudio após liberar. Usa reflection no `_coordinator`; aceitável como seam de teste.
3. **`WaitForPoll` bloqueia thread/lock — aceita como risco residual.** `WindowsDisplayService.cs:1063-1067` continua bloqueante; `VerifySnapshot` segura `_writeGate` e o lock de mutação durante a janela de até 6 s. É cancelável, mas não assíncrono; se o caminho rodar na thread de UI, a janela pode congelar. Não foi alterado neste patch; fica como risco assumido, sem validação em hardware.
4. **Rollback com token default — aceita e documentada.** `WindowsDisplayService.cs:609-622` explica que o restore do baseline deve terminar e verificar mesmo após cancelamento; abortar por cancelamento poderia deixar a máquina na topologia falha. Decisão fail-closed; pode somar até 6 s. A decisão incerta ainda interrompe o rollback pelo gate.
5. **Pacing da re-resolução GDI — fechada.** `WindowsDisplayService.cs:984-1015` limita a uma resolução por intervalo; o teste de nome oscilante (`DisplayRestoreConvergenceTests.cs:298`) prova o limite e o rename `DISPLAY1`→`DISPLAY2` continua coberto (`:184` e `:218`).

- **VerifySnapshot:** token e `EnsureMutationAllowed` por poll, deadline com `InvalidOperationException` e decisão incerta propagada (`WindowsDisplayService.cs:634-644`).
- **VerifyDisplayMode:** segue o nome GDI renomeado e mantém o deadline de 3 s (`:984-1015`); seams GDI são internos, produção fica nativa.
- **UI:** `CanToggleAutomation` inclui `AutomationState.Applying`; `CanEnableAutomation` é usado em `BuildAutomationSettings` (`src/CouchPad.App/ViewModels/MainWindowViewModel.cs:220-228, 855`).
- **Cobertura:** fencing da D086 (`tests/CouchPad.Core.Tests/DisplayServiceFencingTests.cs:117-283`) e restore/journal (`tests/CouchPad.Core.Tests/RescueRestoreStabilizationTests.cs`).
- **Não verificado:** hardware/TV, congelamento real de UI durante o poll e comportamento do driver HDMI com rename; o gate e a revisão são apenas de código e testes.
