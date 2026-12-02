# Fila de validação sequencial

- Data: 2026-12-02
- Regra: `AGENTS.md` — uma validação por vez, com evidência registrada antes
  da próxima; continuar automaticamente; pedir apenas ação física indispensável;
  parar em falha de rollback, tela preta ou watchdog que não restaura.
- Estado atual: `1.0.40` **publicada como estável em 02/12/2026**. Base
  `1b63b2b`; commit de release `e8fa264`. O gate da publicação tem **543
  testes** (444 Core + 99 App), build Debug/Release 0 avisos/0 erros e smoke
  1020/780/640 pt/en; o código em `42cdbc0` tem **544** (445 Core + 99 App),
  com o teste async novo. Após o merge da UI de notificações, o HEAD `df7fbdb`
  tem **547** (445 Core + 102 App), build 0/0 e smoke, com o helper no payload e
  a notificação habilitada por padrão. O candidato **1.0.41** (`5baf423`) mantém
  os 547 testes e o helper no payload; instalador local gerado em `bba997f`
  (`1.0.41+bba997f`, 125.359.860 bytes, SHA-256 `5AC630D9…E8A32`), não
  publicado e sem PDBs. O instalador 1.0.40
  foi gerado de worktree limpo (`1.0.40+e8fa264`, 84.366.785 bytes, SHA-256
  `DC1830E7FF9A1D502AB701824AC4D52CE35AE06EC5AAEB15ABBD5973385E9D1E`).
  Falta instalar/validar em conta padrão e hardware/TV. A 1.0.39 foi publicada
  como pré-release em 01/12/2026 e é a base instalada informada pelo lead. A
  1.0.38 segue validada em campo e retida. O item 16 abaixo é histórico do
  candidato 1.0.33.

## Status das fases

| Fase | Estado | Evidência/limite |
|---|---|---|
| P0–P3 | Aceitas | Shell, componentes, simulação, journal e persistência |
| P4 display | **Aceita com limitação** | Hardware: TvOnly/Extend, rollback, falha/cancelamento, desconexão e kill após retorno do CCD; morte dentro de `SetDisplayConfig` não comprovada |
| P5 áudio | **Aceita com limitações** | Aceite do usuário em 11/11/2026; hardware: fluxo com controle simulado, troca/restore, falha, cancelamento, endpoint ausente, crash do filho de teste e rescue de produção; HDR adiado |
| P6 rescue/tray/autostart | Aceita em 13/11/2026 | Logon, bandeja, recuperação assistida e autostart verificados |
| P7a docs/a11y/screenshots | **Aceita em 13/11/2026** | A11y, i18n, UIAutomation, screenshots e notas concluídos; Narrator/NVDA manual pendente |
| P7b release | **Aceita** | Instalador em conta padrão, autostart, reinstalação, desinstalação e tag `v1.0.0` |
| Candidatos 1.0.21–1.0.33 | **Histórico** | Modo/escala da TV, shell 1.0.24, correções de display/áudio, estabilização da topologia e ativação por flags com fallback (D082, D084–D088); o item 16 preserva essa trilha e não é o estado atual |
| 1.0.38 | **Validada em campo, retida; aceite de hardware/TV pendente** | Gate final `bd80f2b`: 526 testes (85 App + 441 Core), 0/0, smoke e i18n 243/243, aprovado com ressalvas; instalador 1.0.38 instalado e validado em campo, retido; fixes de restore/toggle em `fix/1.0.38-hardening` (`bd80f2b`), não publicados; checklist em `docs/test-checklist-1.0.38.md` |
| 1.0.39 | **Publicado como pré-release em 01/12/2026** | Aurora, remoção da combinação/`KeyChip`, restore/`VerifySnapshot`, GDI, toggle em `Applying` e testes D086; gate 532 testes (444 Core + 88 App), 0/0, smoke 1020/780/640 e i18n 245/245; instalador `1.0.39+40481e3` (84.369.091 bytes, SHA `2D3E71A9…32D4`); notas em `docs/release-notes-1.0.39.md` |
| 1.0.40 | **Publicada como estável em 02/12/2026** | Distribuição nova dos cards (3/2/1), Transição compacta a partir de 360 px, subtítulo do hero à esquerda e plano puro `MainWindowLayout`; 11 testes novos; gate 543 testes (444 Core + 99 App) na publicação e 544 (445 Core + 99 App) no código `42cdbc0` (HEAD de docs/script na época, `d5db9f4`); instalador `1.0.40+e8fa264` (84.366.785 bytes, SHA `DC1830E7…9D1E`), não instalado; notas em `docs/release-notes-1.0.40.md` |
| 1.0.41 | **Candidato local, não publicado** | Notificação nativa de contagem regressiva habilitada por padrão e helper em `notifications\` no payload; 547 testes (445 Core + 102 App), 0/0 e smoke 1020/780/640; notas em `docs/release-notes-1.0.41.md` |

## Fila, em ordem

### 1. Watcher de gamepad físico

- **Nome no candidato 1.0.4 (D069):** seleção XInput preservada. O nome é associado ao slot pelo par fabricante/produto. Build Release 0/0, 267 testes e smoke passaram, incluindo IDs do Ultimate 2, Ultimate 2C e fallback. O controle estava desligado durante a consulta, então a identificação na interface aguarda confirmação física.

- **Dono:** OpenCode.
- **Implementação:** `WindowsGamepadWatcher` via XInput, polling dos quatro slots; ativação opt-in com `--windows-gamepad`; a simulação segue padrão. Build 0/0, smoke OK e 197 testes aprovados. Dispositivos HID sem XInput estão fora deste slice (D050).
- **Status:** validação física em andamento; ativação, desligamento e cancelamento de ativação foram observados. A reconexão durante o atraso tem relato visual, mas carece de timestamps/eventos independentes e revisão da evidência. O journal foi limpo nas restaurações posteriores documentadas abaixo. O usuário dispensou trabalho adicional no botão de ativação em 12/11/2026; seu teste físico não é critério pendente.
- **Confirmação visual:** usuário informou AOC normal e Samsung sem imagem; controle mantido desconectado.
- **Investigação somente leitura:** XInput retornou sucesso no slot 0 e `ERROR_DEVICE_NOT_CONNECTED` nos slots 1–3. O Windows listou presente `Controlador XBOX 360 para Windows` (USB `VID_2DC8&PID_310B`); não está comprovado que corresponda ao controle desconectado. Isso pode explicar o journal ativo. Nenhum dispositivo foi alterado.
- **Retirada do receptor, 12/11/2026:** após o usuário remover o receptor, os quatro slots retornaram `ERROR_DEVICE_NOT_CONNECTED`; o journal estava ausente, o probe indicou `InternalOnly` com AOC ativo e TV inativa e os três papéis de áudio apontavam ao endpoint anterior do AOC. O usuário confirmou imagem normal no AOC e ausência da área de trabalho na Samsung. A duração do atraso e volume/mudo não foram medidos nesta observação.
- **Receptor reconectado com controle desligado, 12/11/2026:** usuário identificou o controle como 8BitDo Ultimate 2 e informou receptor reconectado com controle desligado; leitura mostrou os quatro slots desconectados, journal ausente e AOC ativo sem TV. Isso não demonstra que o receptor necessariamente mantém XInput ativo; medir desligamento com receptor conectado continua pendente.
- **Ativação por controle físico, 12/11/2026:** usuário ligou o Ultimate 2 com receptor conectado e confirmou Samsung com imagem e AOC apagado. Probe indicou `TvOnly`, TV ativa, monitor inativo; áudio Samsung nos três papéis e journal `active`. A duração da contagem não foi medida.
- **Desligamento com receptor conectado, 12/11/2026:** usuário desligou o controle e confirmou AOC normal e Samsung sem área de trabalho. Leitura posterior: quatro slots XInput desconectados, journal ausente, `InternalOnly`, AOC ativo e TV inativa; os três papéis de áudio, volume 1 e mudo corresponderam ao baseline capturado. A duração da contagem ainda não foi medida.
- **Tentativa de cancelamento, 12/11/2026:** usuário relatou que a contagem não apareceu. Consulta posterior mostrou XInput sem controle, journal ausente, AOC ativo, automação ligada e atraso de ativação configurado para 5 s; usuário informou receptor conectado e controle desligado. Resultado inconclusivo: a consulta posterior não prova se o controle chegou a ser detectado durante a tentativa.
- **Contagem de ativação, 12/11/2026:** com atraso configurado para 5 s e receptor conectado, o usuário ligou o controle, confirmou que viu a contagem e que a Samsung assumiu a imagem. Leitura posterior confirmou `TvOnly`, áudio Samsung nos três papéis e journal `active`. A duração exata não foi cronometrada.
- **Cancelamento da ativação, 12/11/2026:** usuário ligou o controle e retirou o receptor durante a contagem de 5 s; confirmou que o AOC permaneceu normal. Consulta posterior confirmou `InternalOnly`, journal ausente e áudio anterior nos três papéis, volume e mudo. A ausência de uma mudança transitória de tela tem confirmação visual do usuário.
- **Tentativa de reconexão durante desativação, 12/11/2026:** com atraso de desativação ajustado para 5 s, usuário informou retorno ao AOC. Após a tentativa, o receptor estava conectado e o controle desligado; leitura mostrou quatro slots desconectados, `InternalOnly` e journal ausente. Resultado inconclusivo para cancelamento: não houve evidência de reconexão XInput durante a contagem.
- **Repetição da reconexão, 12/11/2026:** usuário relatou retirada e reconexão do receptor durante a contagem, com Samsung mantendo imagem e controle reconectado. Leitura posterior confirmou slot XInput 0 conectado, `TvOnly`, áudio Samsung nos três papéis e journal `active`. Não foram capturados timestamps nem eventos XInput intermediários; o cancelamento efetivo durante o intervalo não está comprovado de forma independente.
- **Retorno após reconexão, 12/11/2026:** após desligar o controle, o usuário confirmou AOC normal e Samsung sem área de trabalho. Leitura confirmou `InternalOnly`, journal ausente e endpoint AOC nos três papéis com volume e mudo anteriores.
- **Validar:** reconexão durante o atraso com evidência independente e revisão
  dos cenários do controle; os cenários já observados estão descritos acima.
- **Evidência:** hardware + logs + estado/journal.

### 2. Launcher real

- **Dono:** OpenCode.
- **Implementado e validado:** Steam e Hydra Big Picture em hardware, restore de tela/áudio e preservação da instância Hydra preexistente. Steam próprio sai do Big Picture e permanece aberto, conforme escolha do usuário; instâncias preexistentes não são fechadas. Sem kill forçado.
- **Limites:** launcher ausente foi injetado com serviços reais de hardware e rescue; ausência física e detecção de caminho pelo backend não foram exercitadas. Hydra próprio permaneceu com processos ativos após saída visual. Evidências em `docs/launcher-validation.md`.
- **Evidência:** hardware + captura/estado.

### 3. P6 — rescue no logon, bandeja e autostart

- **Dono:** OpenCode.
- **Validação sem TV concluída:** instância única na janela real, coordenação de startup com rescue concorrente e nova tentativa assistida com backend falso. O iniciador de produção e o rescue assistido abriram o App com journal ausente. Evidências em `docs/p6-recovery-matrix.md`.
- **Itens 4–6 verificados:** instalação e remoção da tarefa no Agendador, disparo automático no logon com journal ausente, reabertura pela bandeja, desativação com restauração de tela/áudio na Samsung/AOC e saída em repouso. Build 0/0, 258 testes e smoke após a matriz.
- **Autostart verificado:** ambas as tarefas por usuário retornaram 0 no logon real e o App abriu pelo rescue. Build final 0/0, 259 testes e smoke.
- **Rescue real verificado:** logon com journal `pending` criado antes de apply e recuperação assistida pelo botão após interrupção de sessão `active` com Somente TV e áudio na Samsung.
- **Evidência:** teste de crash/reinício, matrix P6, tag `v0.6.0-hardware`.

### 4. Notificação nativa (no app instalado)

- **Dono:** OpenCode.
- **Payload pronto:** desde a D094 o helper `CouchPad.Notifications.Windows` faz parte
  do instalador em `notifications\`; o `Build-Installer.ps1` publica o projeto e falha
  se o EXE ou o ícone faltarem.
- **Teste direto:** toast testado ao vivo do payload (banner sem duplicação,
  progresso, remoção e retrigger), capturas em
  `C:\Users\Usuario\OpenBot\Shared\couchpad\qa-1041-visual\`.
- **Pendente:** teste visual no app instalado (contagem, atualização e
  cancelamento); hardware/TV segue pendente.

### 5. HDR (adiado)

- **Dono:** futuro/OpenCode.
- **Validar:** detecção de suporte, captura, reaplicação e restore sem forçar
  HDR incompatível.
- **Evidência:** hardware; não contar como aprovado antes disso.

### 6. P7a — docs, a11y, screenshots

- **Dono:** OpenCode.
- **Status:** aceita em 13/11/2026.
- **Concluído:** checklist de a11y, contraste, foco/nomes via UIAutomation nos
  3 breakpoints, i18n 157 chaves, fluxos de bandeja/autostart/recuperação
  revisados, 6 capturas oficiais em `docs/screenshots/`, README e notas de
  release atualizados.
- **Pendente:** Narrator/NVDA manual; interação do menu nativo da bandeja com
  leitor de tela; anúncio da contagem em atraso de 5 s pode ser verboso.
- **Evidência:** docs + capturas versionadas + build/testes/smoke.

### 7. P7b — release

- **Dono:** OpenCode.
- **Validado:** regressão Debug e Release, 259 testes por configuração, smoke, watchdog e rescue, instalação sem elevação, padrões de primeiro uso, bandeja, autostart, reinstalação e desinstalação em conta padrão.
- **Evidência:** `docs/install-validation.md`, SHA-256 do instalador, notas v1.0.0 e tag `v1.0.0`. Distribuição sem Authenticode (D067).

### 8. Correção de recuperação após mudança de LUID (1.0.11)

- **Dono:** OpenCode.
- **Status:** corrigido e instalado como candidato local `1.0.11`; publicação pendente.
- **Implementação:** `DisplaySnapshotRehydrator` remapeia adapter/source do
  journal por `DevicePath`/EDID para as identidades atuais. Se a topologia
  reidratada já é o baseline ativo, o restore termina sem `SetDisplayConfig`.
- **Evidência:** journal real de 15/11/2026 com AOC `59140` reidratado para
  `59029` (`STRICT=False`, `REHYDRATED=True`); `DisplaySnapshotRehydratorTests`;
  build Debug/Release 0/0; 286 testes na época; smoke; instalação 1.0.11 sem
  elevação; abertura sem banner de recuperação; tasks de logon preservadas.
- **Pendente:** publicar o instalador 1.0.11/1.0.12 com SHA-256 e release notes;
  repetir a recuperação assistida em hardware em uma janela controlada, se
  necessário. Instalador local 1.0.11: 84.286.297 bytes, SHA-256
  `74605662FFD3437E78448AC2D0B300FBFA3B561D479E8A7D38F953715584A1EC`.

### 9. Perfis de ambiente (1.0.12)

- **Dono:** OpenCode.
- **Status:** implementado e instalado localmente; publicação pendente.
- **Implementação:** `AppSettings.ActiveProfileId` + `EnvironmentProfiles`;
  migração de configurações antigas para perfil padrão; seletor, criação,
  renomeação e exclusão na tela de Display; espelhamento do perfil ativo nos
  campos de hardware de startup.
- **Evidência:** `JsonAppSettingsStoreTests`, `EnvironmentProfileTests`,
  troca Sala → Quarto via UIAutomation com escritas de hardware desligadas no
  build e no executável instalado; 6 capturas atualizadas; build/testes/smoke.
- **Pendente:** publicar o instalador 1.0.12 com SHA-256 e release notes.
  Instalador local: 84.294.096 bytes, SHA-256
  `E5DE69BFBFCB7CA8EC5F513B1070007C8D8B819F31E642C50C36C2523DA6F84A`.

### 10. Diagnóstico da identificação (1.0.13)

- **Dono:** OpenCode.
- **Status:** implementado e instalado localmente; publicação pendente.
- **Implementação:** expander no card Display com perfil, TV, monitor e áudio;
  EDID, HDMI, ativo/disponível, motivo da escolha e confiança alta/média/baixa.
  Nenhuma escrita de display/áudio.
- **Evidência:** `HardwareDiagnosisTests`; build/testes/smoke; expander aberto
  por UIAutomation no executável instalado. No hardware real, o diagnóstico
  mostrou TV e monitor com confiança alta nos displays e áudio ambíguo com duas
  saídas Samsung, sem selecionar nem escrever. Instalador local: 84.283.279
  bytes, SHA-256 `109DE17A9AF1E24AAA1000DB373B95EAB28B20C4D4F20BFC7EB707349722F373`.

### 11. HUD de desempenho — Fase 1 (1.0.14)

- **Dono:** OpenCode.
- **Status:** implementado, instalado e validado em simulação/produção; chord
  físico validado em 1.0.18 (item 15); aceite pendente. **Removido na 1.0.20
  (D081).**
- **Implementação:** HUD Avalonia click-through/topmost/sem foco; sampler
  Windows via PDH/GetSystemTimes/GlobalMemoryStatusEx; XInput button source;
  chord LB+RB+Y; modal de métricas/aparência; settings persistidos.
- **Evidência:** build Debug/Release 0/0, **309 testes**, smoke; modal aberto e
  salvo por clique real; HUD oculto antes da sessão e visível após automação
  simulada; sampler real mostrou CPU/GPU/RAM/VRAM/processo/resolução; estilos
  `WS_EX_TRANSPARENT`, `WS_EX_NOACTIVATE` e `WS_EX_TOOLWINDOW` confirmados;
  HUD aberto no executável instalado 1.0.14, com tasks preservadas.
- **Chord físico:** validado em 1.0.18 no controle físico (8BitDo Ultimate 2,
  XInput, slot 0), no build instalado: o log do monitor XInput mostrou
  `0x8300 decoded=Y,LB,RB` segurado por ~2,7 s e o HUD sumiu e voltou. Ver
  item 15.
- **Pendente:** publicação. FPS/frame time/temperatura ficam para as próximas
  fases. Instalador local: 84.337.865 bytes, SHA-256
  `A745068F7A6FA4D3A8025A706C8292B90C73D50F7EC31E35C53BAED89D7032E0`.

### 12. Correção das barras de GPU/VRAM do HUD (1.0.15)

- **Dono:** OpenCode.
- **Status:** corrigido, instalado e validado no executável 1.0.15; publicação
  pendente. **Removido na 1.0.20 (D081).**
- **Causa:** o XAML do HUD e do modal usava `{DynamicResource CouchPad.Accent2}`,
  token que não existe em `Themes/Tokens.axaml`. O recurso não resolvia e a
  barra ficava invisível.
- **Implementação:** GPU/VRAM passam a usar `CouchPad.Info`; barras de
  percentual e proporção recebem largura mínima de 2 px para valores baixos.
- **Evidência:** build Debug/Release 0/0, **310 testes**, smoke; captura do HUD
  real mostrando CPU 8%, GPU 1% e barras desenhadas. Novo teste
  `Dynamic_theme_resources_used_in_xaml_exist_in_tokens` cobre a regressão.
- **Instalação:** executável 1.0.15 validado; HUD real com GPU 0% e modo
  simulação com GPU 74%/VRAM 7,2 GB exibindo as barras azuis. Tasks
  preservadas, journal ausente, `settings.json` restaurado por hash.
  Instalador: 84.333.243 bytes, SHA-256
  `9DEF26147CD7B2DF66715B448B7C9E7B69BC328D605B7AB7B9A2B016D8748A6B`.
- **Pendente:** publicar. Chord validado em 1.0.18 (item 15).

### 13. Redesenho do shell com card HUD (1.0.16)

- **Dono:** OpenCode.
- **Status:** implementado, instalado e validado em capturas; aceite pendente.
  **Removido na 1.0.20 (D081).**
- **Implementação:** cabeçalho com logo em bloco, regra de acento e status;
  card HUD em linha inteira na primeira tela com toggle, configurar, estado,
  posição, atalho, sessão, chips e prévia; cards reorganizados; ordem de foco
  por breakpoint; tokens de HUD compartilhados; `HudText` centraliza chaves.
- **Evidência:** build Debug/Release 0/0, **310 testes**, smoke; capturas
  `p7a-*` atualizadas a partir do executável instalado em 3 colunas (1020),
  2 (780) e 1 (640) nos dois idiomas.
- **Instalação:** 1.0.16 validada; toggle do card criou o overlay `Desempenho`
  e persistiu `performanceHudEnabled`; `settings.json` restaurado por hash,
  tasks `Ready` e journal ausente. Instalador: 84.339.291 bytes, SHA-256
  `C4D587C97ED53011CDF9BBDC2DF75F43FA947CDCFEC9B46497EFFEFD6971809B`.
- **Pendente:** publicar; chord validado no item 15.

### 14. FPS via RTSS (Fase 2)

- **Dono:** OpenCode.
- **Status:** validado com RTSS real; implementação, correções de leitura e
  validação concluídas. **Removido na 1.0.20 (D081).**
- **Implementação:** `IFrameRateSource` no Core; `RtssFrameRateSource`
  (P/Invoke kernel32 para `RTSSSharedMemoryV2`) e `RtssSharedMemoryParser`
  (puro) em `Platform.Windows`, integrados ao `WindowsPerformanceSampler`.
  Métrica opt-in, fora dos defaults; leitura read-only, sem injeção, driver,
  admin ou encerramento de processos. Sem RTSS ou sem frames, o HUD mostra `—`.
  A fonte usa a média de janela (`dwFrames`/`dwTime0..dwTime1`) e teto de
  999 FPS; a leitura usa o bloco local `RTSSSharedMemoryV2` (o `Global\` é
  negado nesta máquina e o fallback cobre). UI no overlay, modal e card, com
  i18n pt-BR/en.
- **Evidência:** build Debug/Release 0/0, **332 testes**, smoke; simulação com
  overlay em 107 FPS e card em 144 FPS; validação real com Silent Hill 2
  (`SHProto-Win64-Shipping`, D3D12, PID 19248 em foreground): 40/40 amostras
  numéricas, sem `null` e sem outliers de ~1 FPS, com o FPS acompanhando o jogo
  (run 1 48,2–49,2; runs seguintes 35,9–39,4 conforme variação de cena/GPU do
  próprio jogo). Correções aplicadas: layout real da entrada (sem dwFlags;
  time0@268, time1@272, frames@276), teto de cópia 16 MiB e média de janela.
  `RtssSharedMemoryParserTests` e `PerformanceFrameRateTests` cobrem o parser e
  o contrato.
- **Decisão:** D080.

### 15. Correção do chord do HUD (1.0.18)

- **Dono:** OpenCode.
- **Status:** corrigido, instalado e validado no controle físico; publicação
  pendente. **Removido na 1.0.20 (D081).**
- **Causa:** `WindowsGamepadButtonSource` só publicava o evento quando o
  conjunto de botões mudava. O detector de chord depende do estado contínuo para
  medir o hold de 800 ms, então recebia um único evento e nunca confirmava
  `LB+RB+Y`.
- **Correção:** o contrato passou a reportar o estado a cada poll (~30 Hz) em
  `IGamepadButtonSource.ButtonsReported`; a detecção de borda/hold fica no
  consumidor. Teste de regressão cobre o hold.
- **Evidência:** build Debug/Release 0/0, **333 testes** (283 Core + 50 App) e
  smoke; no build `1.0.18` instalado, o controle físico (8BitDo Ultimate 2,
  XInput, slot 0) apareceu no log do monitor XInput como
  `0x8300 decoded=Y,LB,RB` segurado por ~2,7 s, e o HUD sumiu e voltou com o
  chord.
- **Pendente:** publicar.

### 16. Automação na TV — candidato 1.0.33 (histórico)

> **Histórico:** esta seção descreve o candidato 1.0.33 e seus 463 testes. O
> estado atual é a 1.0.38, com o checklist em
> `docs/test-checklist-1.0.38.md` e os fixes de restore/toggle em
> `fix/1.0.38-hardening` (`bd80f2b`), ainda não publicados. Não use os números
> desta seção como gate vigente.

- **Dono:** OpenCode.
- **Status:** implementado e documentado; o instalador 1.0.33 do release foi
  gerado de `e948c12` e **ainda não foi instalado**. O instalado é o de
  `9c68bf8` (inclui D087, mas não a correção de escala de `e948c12`) e será
  substituído quando a recuperação assistida liberar a tela. A validação pelo
  checklist de 6 etapas ainda não ocorreu; **não está concluída**. O instalador
  de 25/11 não tem valor de teste.
- **Rodada de 27/11/2026 16:42–16:44 (corrigida):** ativação `TvOnly` em ~1 s
  com journal `active` e desativação `InternalOnly` em ~1 s com journal limpo,
  confirmadas visualmente. O log local registra `topology-apply via=flags`, que
  só existe a partir de `7c09ef3` (D087); o payload de 25/11 não contém essa
  string. Logo, a rodada já usava um binário com D087 (instalação das 16:41) e
  **não** o `46d8169`/D086. Trigger e configuração não ficaram documentados: ela
  não conta como etapa 1 e fica como primeira ocorrência do caminho de flags em
  hardware.
- **Por que agora:** a sequência 1.0.30–1.0.33 corrigiu falhas que só aparecem
  em hardware — EDID em cache desatualizado, endpoint HDMI recriado com GUID
  novo, leitura de topologia antes da estabilização do driver e arranjo
  recusado pelo driver.
- **Instalador do release, de `e948c12` (NÃO instalado):**
  `artifacts/installer-1.0.33/e7fb034e29194703a7e45a6691a9628b/output/CouchPad-Setup-1.0.33-win-x64.exe`,
  84.371.226 bytes, SHA-256
  `25326DEDE01C65AF5679EED8E013B96392ECF6DAF9660DE4DB590B70CA69D573`, product
  version `1.0.33+e948c12`, gerado de worktree limpo. Bytes, SHA-256, commit e
  `installed=no` conferem com `install-record-1.0.33.txt` e com o `.sha256` no
  mesmo diretório.
- **Instalador de `9c68bf8` (instalado, superseded):**
  `artifacts/installer-1.0.33/e8fe5285.../output/CouchPad-Setup-1.0.33-win-x64.exe`,
  84.340.703 bytes, SHA-256
  `BF189F1823C9FBB621A914F7185B6726C71D3D550DA9C82077F169AFCD6F8DBD`; App e
  rescue `1.0.33.0`, product version `1.0.33+9c68bf8`, instalado em 27/11/2026
  16:49. Segue em uso até a recuperação assistida liberar a tela.
- **Instalador de 17:03 (superseded):**
  `artifacts/installer-1.0.33/f6a034b9.../output/CouchPad-Setup-1.0.33-win-x64.exe`,
  84.366.565 bytes, sem registro de instalação.
- **Instalador de 25/11 (superseded):**
  `artifacts/installer-1.0.33/881a167c.../output/CouchPad-Setup-1.0.33-win-x64.exe`
  com 80,4 MB, 25/11/2026 15:49, SHA-256
  `E0EA0CE0292BD04DF5C088723B799DCD4A3D43BB206B842880F829C87855D493`;
  instalado às 15:51 com App/rescue 1.0.33.0. Não contém os 11 arquivos
  posteriores (D087 e o fallback de `InternalOnly`).
- **Achado de escala na ativação de 27/11/2026 (D088, corrigido em `e948c12`):**
  a escala de 200% do perfil não foi aplicada porque o prefixo de identidade
  saiu `SAM7167SAMSUNG` em vez de `SAM716716780800`; a TV ficou no 250%
  recomendado do Windows e nenhum evento de escala foi registrado. A identidade
  agora vem do EDID (serial string 0xFF, serial number em decimal e, por fim, o
  nome do monitor), com `scale-skip` por motivo (`no-scale-requested`,
  `edid-unavailable`, `identity-incomplete`, `dpi-key-missing`,
  `dpi-key-ambiguous`) e `scale-apply` com percentual e resultado. `FindKey` exige
  prefixo seguido de `_` e recusa mais de uma chave correspondente; o diagnóstico
  só sai com `DiagnosticsEnabled` ligado, e o seam de teste não escreve no log
  real. Limitação: mapping/lista não representam 225 e 250; os perfis só aceitam
  100, 125, 150, 175 e 200. Dono do código: couchpad-dev; parecer:
  couchpad-review.
- **M1 fechado (27/11/2026):** o caso negativo da theory do gate de rescue
  cobre `Committed` e `Aborted`, exige apenas `validate` na lista nativa e
  resulta em `RescueDecisionUncertainException` com a decisão inalterada; a
  mutação do gate agora falha. O gate passou a 463 testes (75 App + 388 Core) com
  a correção de escala em `e948c12`; 462, 460 (HEAD `b16812b`) e 457 são gates
  anteriores. O commit de teste e docs fica com o lead.
- **Escopo atual:** 11 arquivos — 8 modificados + `DisplayDiagnostics.cs`,
  `DisplayCallTestHelpers.cs` e `DisplayTopologyApplyFallbackTests.cs`.
- **Pré-condição:** instalador de `e948c12` gerado de worktree limpo e
  registrado, mas **não instalado**; falta instalá-lo quando a recuperação
  assistida liberar a tela, antes da validação.
- **Sequência, uma etapa por vez:**
  1. **Ativar com o controle físico** usando um perfil com resolução/Hz/escala
     definidos. Esperado: topologia aplicada pelo flag do Windows (equivalente
     ao Win+P), fallback fornecido só em 31/50/87, sem rollback espúrio; no
     fallback de `InternalOnly`, manter só o monitor interno (sem
     clone/extensão); modo e escala do perfil aplicados; áudio na TV; journal
     `active`; e `display-diagnostics.log` mostrando o caminho usado. Evidência:
     imagem na TV, card de automação, `session.json`,
     `%LOCALAPPDATA%\CouchPad\logs\display-diagnostics.log` e log.
  2. **Desconectar o controle.** Esperado: retorno ao monitor interno e ao
     áudio anterior, journal limpo. Evidência: imagem no monitor, áudio
     restaurado e ausência de `session.json`.
  3. **Reconectar a TV** para forçar um GUID novo de áudio, abrir o App e
     conferir permissões de escrita. Esperado: IDs/nomes re-ancorados sem
     revogar as permissões nem deixar o toggle travado (1.0.31/1.0.32).
     Evidência: card de configuração, settings e log.
  4. **Forçar uma falha de modo** (por exemplo, modo listado que a TV recusa).
     Esperado: mensagem localizada e acionável, sem texto técnico em inglês, e
     rollback para o baseline (1.0.30/D084).
  5. **Testar perfil sem escala de DPI.** Esperado: a automação segue com
     display e áudio, sem bloquear por causa da escala (1.0.26).
  6. **Publicar** o instalador 1.0.33 regerado, com tag, SHA-256 e release
     notes.
- **Critério de parada:** rollback falhou, tela preta, watchdog não restaurou
  ou journal ficou `active` sem explicação. Parar, preservar log e journal e
  não iniciar a etapa seguinte.
- **Desconhecido:** se o falso negativo de topologia ainda ocorre com outra TV
  ou cabo; o tempo real de estabilização do driver nesta máquina; o
  comportamento do fallback 31/50/87 no driver real; e o comportamento do 4K60
  quando a TV recusa o modo apesar de listá-lo.

## Próxima ação

Instalar e validar o pacote **1.0.41 candidato** em conta padrão, sem elevação,
com o usuário presente. O instalador foi gerado a partir de `bba997f`; falta o
aceite de instalação, reinstalação, desinstalação e hardware/TV. Use o checklist
da 1.0.38 como base e confira a distribuição nova dos cards, a Transição
compacta, o subtítulo do hero e a notificação nativa no app instalado.

- Instalador: `artifacts/installer-1.0.41/3a859a5a.../output/CouchPad-Setup-1.0.41-win-x64.exe`,
  125.359.860 bytes, SHA-256
  `5AC630D928AB39AFB42D9E87288F28440B7887EFB3354777A7806FB8C45E8A32`,
  product version `1.0.41+bba997f`; App, rescue e helper `1.0.41.0`; payload sem PDBs.
- Gate do candidato: 547 testes (445 Core + 102 App), 0/0 e smoke
  1020/780/640 pt/en; o main em `5baf423` tem 547 (445 Core + 102 App). O layout
  tem testes puros e capturas, mas não validação em TV.
- Riscos a observar no aceite: hardware/TV não validados desde a 1.0.39,
  renderização do layout fora dos breakpoints medidos, leitor de tela manual e
  Focus Assist/notificações desativadas podem ocultar o toast.
- Depois do aceite: atualizar README, capturas oficiais e este arquivo; não há
  nova publicação nesta etapa.
- A 1.0.39 é a pré-release publicada; a 1.0.38 continua retida e não foi
  reescrita.
- Continuam fora desta fila: reconexão do watcher com evidência independente e
  HDR.
