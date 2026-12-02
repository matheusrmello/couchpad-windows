# Histórico de versões

## 1.0.41 (2026-12-02, publicado como estável em 02/12/2026)

- Notificação nativa do Windows para a contagem regressiva, na ativação e na
  restauração: banner com título, texto localizado e barra de progresso; o toast
  é removido ao aplicar ou cancelar.
- A notificação fica habilitada por padrão. O helper roda isolado em
  `CouchPad.Notifications.Windows.exe`; falha, atraso, bloqueio ou descarte do
  toast não impede nem altera a automação.
- O helper entra no payload do instalador em `notifications\`, publicado
  explicitamente pelo `packaging/Build-Installer.ps1` (Release/`win-x64`
  self-contained, mesma versão do produto). A checagem que recusava notificações
  no payload vira asserção do EXE e do ícone do helper.
- O payload do instalador não leva símbolos: o script remove todos os `*.pdb`
  (gerenciados e nativos, inclusive `notifications\`) e falha se algum sobrar;
  6 PDBs e 105.145.496 bytes descompactados saíram do pacote.
- Correções no fluxo do toast: título sem duplicação, progresso atualizado e
  retrigger serializado; a contagem na janela continua ativa.
- Documentação sincronizada: D094, README, roadmap, fila de validação, ui-spec e
  checklist de a11y; a flag experimental sai das listas.
- Gate desta preparação: 547 testes (445 Core + 102 App), build Debug/Release
  0 avisos/0 erros e smoke 1020/780/640 pt/en.
- Instalador gerado de worktree limpo no commit `bba997f`, com product version
  `1.0.41+bba997f`: 125.359.860 bytes, SHA-256
  `5AC630D928AB39AFB42D9E87288F28440B7887EFB3354777A7806FB8C45E8A32`.
  **Publicado como estável em 02/12/2026.**

## 1.0.40 (2026-12-02, publicado como estável em 02/12/2026)

- Nova distribuição dos cards em 3 colunas: [Automação, Contagem, Launchers],
  [Display, Parâmetros] e [TV, Transição, Gamepad]. Em 2 colunas:
  [Automação, Display, Contagem, Gamepad] e
  [TV, Transição, Launchers, Parâmetros]. Em 1 coluna: Automação, Display, TV,
  Transição, Gamepad, Contagem, Launchers e Parâmetros.
- O card Transição coloca os modos de tela e áudio lado a lado quando a área
  útil do card tem `>= 360 px`; abaixo disso, empilha.
- O subtítulo do hero fica alinhado à esquerda, sob o título.
- O plano do masonry passa a ser puro em `MainWindowLayout.cs`, com os nomes dos
  cards por coluna; `ApplyLayout` só move os controles conforme o plano.
- 11 testes novos de layout (três distribuições, presença única de cada card e
  limite de 360 px). Gate do QA: 543 testes (444 Core + 99 App), build
  Debug/Release 0/0 e smoke 1020/780/640 pt/en.
- Documentação sincronizada: `docs/ui-spec.md`, `docs/ui-a11y-checklist.md`,
  `docs/codebase-map.md`, D093 e fila de validação.
- Instalador gerado de worktree limpo no commit `e8fa264`, com product version
  `1.0.40+e8fa264`: 84.366.785 bytes, SHA-256
  `DC1830E7FF9A1D502AB701824AC4D52CE35AE06EC5AAEB15ABBD5973385E9D1E`.
  **Publicado como estável em 02/12/2026.**

## 1.0.39 (2026-12-01, publicado como pré-release em 01/12/2026)

- Redesign Aurora do shell: hero full-width com título/subtítulo de estado e o
  único toggle “Ouvindo gamepad”; superfícies de vidro com gradiente, borda
  translúcida, raio maior, sombra suave e brilhos radiais estáticos; entrada por
  fade de 200 ms com stagger de 24 ms.
- Cabeçalho concentra marca, idioma, pill de estado e aviso de atualização; em
  largura estreita as ações quebram para uma segunda linha. O seletor de idioma
  sai do rodapé.
- O shell fica com 8 cards em masonry 3/2/1 em 1020/780/640: Automação, Display,
  TV, Gamepad, Contagem, Transição, Launchers e Parâmetros. O card de combinação
  e o controle `KeyChip` foram removidos; as chaves `section.combo`/`combo.*`
  saem dos catálogos e entram as chaves `hero.*`, com 245 chaves em cada idioma.
- No card TV, com resolução Automática a taxa de atualização mostra o item
  “Automático” explícito em vez de uma caixa vazia; com modo concreto, a lista
  continua só com as taxas reais.
- Estabiliza o restore e o `VerifySnapshot` com polling de janela, deadline
  fail-closed, revalidação do gate de rescue a cada iteração e waits
  canceláveis; o journal e o rollback continuam cobertos por testes.
- A re-resolução GDI segue o rename `DISPLAYn` e fica limitada a uma tentativa
  por intervalo, sem spin até o deadline; o cancelamento durante o poll e o
  rollback ainda são exercitados por teste.
- O toggle de automação permanece desabilitado durante `Applying` e reabilita
  após `Active`/`Error`; `SyncAutomation` durante o apply tem teste próprio.
- Cobertura D086: fencing do poll de topologia, decisão incerta e rescue
  exercitados nos testes de display. Gate do QA: 532 testes (444 Core + 88 App),
  build Debug/Release 0/0, smoke 1020/780/640 pt/en e i18n 245/245.
- Documentação sincronizada: `docs/ui-spec.md`, checklist de a11y,
  `docs/codebase-map.md`, D092, fila de validação e estas notas de release.
- Instalador gerado de worktree limpo no commit `40481e3`, com product version
  `1.0.39+40481e3`: 84.369.091 bytes, SHA-256
  `2D3E71A9A50966A1E8806FA7D5E3F36964EE8B45D89914A42DBE07DE7D4C32D4`.
  **Publicado como pré-release em 01/12/2026.**

## 1.0.38 (validada em campo, retida aguardando decisão de publicação)

- O seletor de resolução da TV passa a oferecer apenas Full HD (1920x1080) e
  4K (3840x2160), além de Automático; 1280x720, 2560x1440, 2560x1080, 1920x1200
  e outras resoluções saem do dropdown (D091). Em campo, o dropdown mostrou
  exatamente Automático, 3840×2160 e 1920×1080.
- Perfis antigos com resolução removida normalizam para Automático na carga e
  não são regravados; o refresh é descartado junto e a escala é preservada. A
  normalização vale para settings e perfis. Em campo, 2560x1080 abriu em
  Automático sem apply e sem regravar; 2560x1440/225 abriu em Automático com 225
  preservada e caiu no 4K60, então o clamp 200 não foi exercitado.
- 1080p manteve escala 100–200 e 4K 100–300; 1080p/100 entregou 96 dpi e 4K/225
  entregou 216 dpi. A TV não anunciou 120 Hz em 1080p nesta rodada.
- 4K60 segue como teto; HDR e resoluções acima de 4K60 ficam fora; o cabo atual é
  o limite.
- 504 testes (81 App + 423 Core), build Debug/Release 0/0 e smoke 1020x780 pt/en.
- Instalador gerado de worktree limpo no commit `90ffb7e`, com product version
  `1.0.38+90ffb7e`: 84.352.473 bytes, SHA-256
  `4AC4D5AB7B9707BECED784D9CF1158734960E6D01B7DA8BC7FB9681AC90460EE`.
  **Instalado e validado em campo; retido, não publicado**; `field_validation=passed`;
  settings preservado e restaurado do backup `A64796C4…`; review pendente.

## 1.0.37 (validada em campo e publicada como pré-release)

- Corrige o follow-up #3: quando `DisplayConfigGetDeviceInfo` -3 devolve um
  `cur` inválido (ex.: `1234568`) ou fora da faixa, o valor é tratado como
  desconhecido, nunca preso no alvo nem reportado como efetivo. A escrita -4 é
  tentada e confirmada por `GetDpiForMonitor`; sem confirmação independente, o
  app registra `scale-unverified` e não inventa um percentual.
- Campo: 4K/225% entregou **216 dpi** (`effective=225`, `via=device-info`, sem
  `scale-clamped`); 1080p/100% entregou 96 dpi e o dropdown 1080p ficou em
  100–200. O dropdown 4K mostrou 100–300 com 225, 250 e 300.
- No caso 1920x1200+225%, o log registrou `effective=200` e `scale-clamped`, e o
  GDI mediu **192 dpi (200%)**; o valor bate e não houve o falso “200 com 100”.
- O rollback com 7680x4320@60 devolveu AOC/TV ao baseline idêntico, sem escrita
  de escala no source do AOC. Nesta rodada a leitura -3 foi válida; o caminho
  inválido não foi exercitado em campo e fica coberto por testes/review.
- `DisplayConfig -3/-4` segue não documentado, com fallback `via=registry`; se o
  driver recusar, 225/250/300 são clampados em 200% e registram `scale-clamped`.
- Escopo máximo: 4K60. HDR e resoluções acima de 4K60 ficam fora; o cabo atual é
  o limite.
- 493 testes (78 App + 415 Core), build Debug/Release 0/0 e smoke 1020x780 pt/en.
- Instalador gerado de worktree limpo no commit `dfaac86`, com product version
  `1.0.37+dfaac86`: 84.356.007 bytes, SHA-256
  `32C46DD7657368C24E67545BE9223D1904E0AFFEE95EC1842429CF1036CFEADA`.
  **Instalado e validado em campo; publicado como pré-release** em 30/11/2026:
  [CouchPad 1.0.37](https://github.com/matheusrmello/couchpad-windows/releases/tag/v1.0.37).
  O registro ficou `field_validation=passed` e o settings foi restaurado do
  backup `AA8725FA…`; baseline final AOC 1080p120/96, TV 4K/350 e áudio no AOC.

## 1.0.36 (validada em campo, retida para correção do #3)

- Em 4K (3840x2160), o seletor de escala passa a oferecer 100, 125, 150, 175,
  200, 225, 250 e 300%; 1080p e o modo Automático continuam com 100–200. Perfis
  antigos de 100–200 ficam inalterados; um valor salvo fora da lista do modo
  atual é preservado ao alternar de resolução (D090). Em campo, 1080p/100%
  entregou 96 dpi e o dropdown 1080p ficou em 100–200.
- 225% é o alvo do perfil 4K; em campo, 4K/225% entregou **216 dpi**
  (`effective=225`, `via=device-info`, sem `scale-clamped`). A aplicação continua
  pelo caminho não documentado `DisplayConfigGetDeviceInfo/SetDeviceInfo` -3/-4,
  com fallback `via=registry`; se o driver recusar, o fallback clampa
  225/250/300 em 200% e registra `scale-clamped`.
- O rollback com 7680x4320@60 falhou como esperado, usou `0x060/0x0A0` e deixou
  o baseline AOC/TV idêntico, sem escrita de escala no source do AOC.
- O 200% é evidência histórica da 1.0.35. Na 1.0.36, o restore deixa a TV na
  escala aplicada (225% no alvo 4K), não em 200%.
- Escopo máximo: 4K60. HDR e resoluções acima de 4K60 ficam fora. O cabo atual é
  o limite; instabilidade em 4K60 é limitação do cabo, não do app.
- 486 testes (78 App + 408 Core), build Debug/Release 0/0 e smoke 1020x780 pt/en.
- Instalador gerado de worktree limpo no commit `fe15970`, com product version
  `1.0.36+fe15970`: 84.353.584 bytes, SHA-256
  `11A17D9689ED56CA545E2D806DED2C909F4A1E51C60470F6138F895435CD242C`.
  **Instalado e validado em campo; retido para a correção do follow-up #3, não
  publicado.** O registro do instalador ficou `field_validation=passed` com
  ressalvas, e o settings foi restaurado do backup `AA8725FA…`.
- Ressalva: a leitura `DisplayConfigGetDeviceInfo` -3 pode devolver `cur`
  inválido (`1234568` observado) e o `effective` pode divergir do GDI (200 no log
  contra 100 medido em 1920x1200); é o follow-up #3, a ser corrigido antes da
  publicação.

## 1.0.35 (candidato)

- Aplica a escala do perfil pelo caminho usado pelo app Configurações:
  `DisplayConfigGetDeviceInfo` tipo -3 para leitura e
  `DisplayConfigSetDeviceInfo` tipo -4 para escrita, com passo relativo à escala
  recomendada do monitor. Esse caminho não é documentado pela Microsoft; quando
  o driver não responde, o fallback anterior por registro é usado
  (`via=registry`).
- Medição de campo: 1080p/100% -> 96 dpi (`effective=100`, `via=device-info`) e
  4K/200% -> 192 dpi (`effective=200`, `via=device-info`), sem `scale-clamped`.
  O log `scale-apply` inclui `via`, percentual, efetivo e índice; se o alvo não
  fechar, `scale-clamped` mantém a escala que o Windows aplicou.
- Após o restore, a TV fica na escala aplicada (200% como secundária); a escala
  não é revertida, sem efeito no uso do monitor interno.
- Escopo máximo: 4K60. HDR e resoluções acima de 4K60 ficam fora. O cabo atual é
  o limite; instabilidade em 4K60 é limitação do cabo, não do app.
- Limitação conhecida: escalas de 225% e 250% não são selecionáveis; os perfis
  aceitam 100, 125, 150, 175 e 200%.
- 475 testes (75 App + 400 Core), build Debug/Release 0/0 e smoke 1020x780 pt/en.
- Instalador gerado de worktree limpo no commit `3cbe6d4`, com product version
  `1.0.35+3cbe6d4`: 84.353.956 bytes, SHA-256
  `409D042C9B5A062469B4DBB91D355F089D8494BBD85CC345D1D49FACC2156B0D`.
  **Instalado apenas para a revalidação de campo**; publicado como pré-release
  em 30/11/2026 em
  [CouchPad 1.0.35](https://github.com/matheusrmello/couchpad-windows/releases/tag/v1.0.35).
  Não promovido a estável.

## 1.0.34 (candidato)

- **Limitação conhecida de escala:** o app mede a escala efetiva e registra
  `scale-apply`/`scale-clamped`, mas não garante o percentual absoluto do perfil;
  nesta máquina o Windows manteve a escala já aplicada. Medições de campo:
  1080p/100% resultou em 175% (168 dpi) e 4K/200% em 350% (336 dpi), ambas com
  `scale-clamped`.
- Escopo máximo: 4K60. HDR e resoluções acima de 4K60 ficam fora. O cabo atual é
  o limite; se a validação de campo mostrar instabilidade em 4K60, isso é
  limitação do cabo, não do app.
- Limitação conhecida: escalas de 225% e 250% não são selecionáveis; os perfis
  aceitam 100, 125, 150, 175 e 200%.
- 471 testes (75 App + 396 Core), build Debug/Release 0/0 e smoke 1020x780 pt/en
  no commit `7867687`.
- Instalador gerado de worktree limpo no commit `7867687`, com product version
  `1.0.34+7867687`: 84.345.120 bytes, SHA-256
  `787DFF3492D0F42B7A630F7F58E099A21E7D68D03F39BBCD34308BC067E06ABD`.
  **Instalado apenas para a revalidação de campo**; a escala não fechou e a
  tag, a release e a publicação seguem paradas até a decisão do usuário.

## 1.0.33 (candidato)

- Ativa a topologia pela primitiva do Windows (flags de topologia, equivalente ao Win+P), com fallback para a configuração fornecida apenas nos códigos 31, 50 e 87; outros códigos são falha real (D087).
- A proposta fornecida, usada só no fallback, é derivada do snapshot ativo, preservando os mode records aceitos e reposicionando as sources; sem base com modos, mantém o comportamento anterior (D087).
- No fallback de `InternalOnly`, a proposta mantém apenas o monitor interno; antes o arranjo podia cair em clone/extensão.
- Mantém a verificação de topologia com estabilização (até 6 s) e a de resolução/Hz (até 3 s) da D086.
- Adiciona DisplayDiagnostics em JSONL local (`%LOCALAPPDATA%\CouchPad\logs\display-diagnostics.log`), best-effort, sem PII e fora do fluxo; desligado quando os seams substituem as chamadas nativas (D087).
- Corrige a escala de DPI do perfil: a identidade vem do EDID (serial string 0xFF, depois o serial number field em decimal e só então o nome do monitor); antes o prefixo saía `SAM7167SAMSUNG` em vez de `SAM716716780800`, a chave de DPI não era encontrada e a TV ficava no 250% recomendado do Windows (D088).
- A falha de escala deixa de ser silenciosa: o App registra `scale-skip` com motivo (`no-scale-requested`, `edid-unavailable`, `identity-incomplete`, `dpi-key-missing`, `dpi-key-ambiguous`) e `scale-apply` com percentual e resultado (D088).
- `FindKey` exige o prefixo seguido de `_` e recusa quando há mais de uma chave correspondente; o diagnóstico de escala só é emitido com `DiagnosticsEnabled` ligado, e o seam de teste não escreve no log real (D088).
- Limitação conhecida: o mapping/lista de escalas não representa 225 e 250; os perfis aceitam 100, 125, 150, 175 e 200.
- 463 testes (75 App + 388 Core) no commit `e948c12`, build Debug/Release 0/0 e smoke 1020×780 pt/en em 27/11/2026, conforme verificação do lead; 462, 460 e 457 são gates anteriores.
- M1 fechado: caso negativo da theory do gate de rescue com `Committed` e `Aborted`, apenas `validate` na lista nativa, `RescueDecisionUncertainException` e decisão inalterada; a mutação do gate agora falha.
- Instalador gerado de worktree limpo no commit `e948c12`, com product version `1.0.33+e948c12`: `artifacts/installer-1.0.33/e7fb034e29194703a7e45a6691a9628b/output/CouchPad-Setup-1.0.33-win-x64.exe`, 84.371.226 bytes, SHA-256 `25326DEDE01C65AF5679EED8E013B96392ECF6DAF9660DE4DB590B70CA69D573`. **Não instalado**: o instalado segue o de `9c68bf8` e será substituído quando a recuperação assistida liberar a tela.
- Ficam superseded: o instalador de `9c68bf8` (84.340.703 bytes, SHA-256 `BF189F1823C9FBB621A914F7185B6726C71D3D550DA9C82077F169AFCD6F8DBD`, instalado em 27/11 16:49) e o de 17:03 (`artifacts/installer-1.0.33/f6a034b9.../output/`, 84.366.565 bytes).
- O instalador de 25/11/2026 15:49 (App/rescue 1.0.33.0, SHA-256 `E0EA0CE0292BD04DF5C088723B799DCD4A3D43BB206B842880F829C87855D493`) foi construído antes dos últimos 11 arquivos e também fica superseded; nenhuma release 1.0.33 foi publicada.

## 1.0.32 (candidato)

- Corrige o estado incoerente na primeira abertura após a TV trocar a identidade do endpoint de áudio: as permissões de escrita deixavam de ser revogadas e o painel de configuração de hardware desaparece quando a identidade é re-ancorada automaticamente.
- 422 testes, build Debug/Release 0/0 e smoke.

## 1.0.31 (candidato)

- Corrige a saída de áudio da TV em instalações antigas: quando o ID salvo não existe mais e nunca houve nome gravado, o endpoint ativo é encontrado pelo nome do display da TV e a nova identidade é persistida automaticamente.
- 421 testes, build Debug/Release 0/0 e smoke.

## 1.0.30 (candidato)

- Corrige a ativação em TVs cujo EDID em cache está desatualizado: o EDID deixa de bloquear a aplicação do modo e passa a explicar a falha (`não anunciado pela TV` vs `a TV recusou`).
- Só aplica resolução/Hz em adaptador de vídeo ativo, com espera de até 10 s re-resolvendo o adaptador e uma nova tentativa em `DISP_CHANGE_BADMODE`.
- Mensagens de falha de display e de áudio agora são localizadas (pt-BR/en) e acionáveis, em vez de texto técnico em inglês.
- Resolve a saída de áudio da TV por nome quando o Windows recria o endpoint com um GUID novo, e persiste a nova identidade.
- Corrige o rótulo do endpoint de áudio que mostrava um fragmento de GUID truncado.
- Marca na lista de resoluções os modos que o Windows oferece mas o EDID não anuncia.
- 415 testes, build Debug/Release 0/0 e smoke.

## 1.0.28 (candidato)

- Modos que o Windows oferece mas o EDID da TV não anuncia aparecem marcados como "não anunciado pela TV"; a UI deixa claro por que o 4K60 pode não aplicar.
- Ativação falha antes de qualquer mudança de tela quando o modo pedido não está no EDID, em vez de tentar e abortar com `-2`.
- Mensagens de falha de display agora são localizadas (pt-BR/en) e acionáveis, em vez de texto técnico em inglês.
- Só aplica resolução/Hz em adaptador de vídeo ativo, com espera de até 10 s e uma nova tentativa em `DISP_CHANGE_BADMODE`.
- Corrige o rótulo do endpoint de áudio que mostrava um fragmento de GUID truncado.
- 396 testes, build Debug/Release 0/0 e smoke.

## 1.0.27 (candidato)

- Prefere o adaptador GDI ativo da TV ao aplicar resolução/Hz, evitando `DISP_CHANGE_BADMODE (-2)` quando o Windows mantém um DISPLAY inativo com o mesmo EDID.
- 360 testes, build Debug/Release 0/0 e smoke.

## 1.0.26 (candidato)

- Escala da TV passa a ser best-effort: se o perfil de DPI não existir, a automação ignora a escala e segue com display e áudio, em vez de falhar antes de qualquer mudança.
- 360 testes, build Debug/Release 0/0 e smoke.

## 1.0.25 (candidato)

- Exibe a mensagem real de falha da automação no card Automação (com live region), em vez de apenas o pill "Erro".
- Aguarda a TV ficar pronta (até 2 s) após ativar a topologia antes de aplicar resolução/Hz, evitando falha por corrida com o 4K60.
- A mensagem de modo indisponível agora inclui a resolução e a taxa pedidas.
- 360 testes, build Debug/Release 0/0 e smoke.

## 1.0.24 (candidato)

- Redesenha o shell em masonry: três colunas independentes, cards com altura natural e sem esticamento.
- Separa o card TV (resolução, taxa e escala) do card Display; Parâmetros em duas colunas internas.
- Corrige o crash de redimensionamento ao trocar 3→2→1 colunas.
- 360 testes, build Debug/Release 0/0 e smoke.

## 1.0.23 (candidato)

- Inclui na lista os modos que o Windows expõe para a TV (GDI) mesclados ao EDID; 4K60 aparece quando o driver o oferece, mesmo que o EDID não o declare.
- Corrige o resumo do display para "Tela atual", sem afirmar uma resolução fixa.
- 360 testes, build Debug/Release 0/0 e smoke.

## 1.0.22 (candidato)

- Corrige o modo Automático da TV: selecionar "Automático" agora limpa resolução e taxa do perfil (a escala é preservada), em vez de manter o último modo e aplicá-lo sem aviso.
- 358 testes, build Debug/Release 0/0 e smoke.

## 1.0.21 (candidato)

- Adiciona seleção de resolução, taxa de atualização e escala do Windows da TV por perfil de ambiente.
- Modos lidos do EDID; aplicação via `ChangeDisplaySettingsEx` com validação e rollback; escala por monitor via DPI do Windows.
- 358 testes, build Debug/Release 0/0 e smoke.

## 1.0.20 (candidato)

- Remove o HUD de monitoramento de hardware (CPU, CPU do jogo, GPU, RAM, VRAM, processo, resolução e FPS), incluindo overlay, modal, card, chord, sampler PDH, integração RTSS e settings `performanceHud*`.
- O shell volta a 8 cards; o foco retorna à automação de display, áudio, gamepad e rescue.
- Remove a dependência opcional do RTSS.
- 295 testes, build Debug/Release 0/0 e smoke.

## 1.0.19 (candidato)

- Corrige a leitura de GPU: PDH em Unicode, validação de `CStatus` e filtro das instâncias 3D do processo em primeiro plano (antes o HUD mostrava o pico global e oscilava 0/100%).
- Corrige a barra de VRAM: o total do adaptador é lido do registro (`HardwareInformation.qwMemorySize`, maior adaptador); o texto passa a mostrar usado/total e a barra funciona.
- 342 testes, build Debug/Release 0/0 e smoke.
- Validado no HUD instalado: VRAM com total (`x / 12,0 GB`) e GPU por processo (67% no Elden Ring).

## 1.0.18 (candidato)

- Corrige o atalho do HUD no controle: o estado do gamepad agora é reportado a cada poll (~30 Hz), permitindo ao detector medir o hold de 800 ms. Antes o evento só disparava em mudanças e o chord nunca era detectado.
- Renomeia `IGamepadButtonSource.ButtonsChanged` para `ButtonsReported` (contrato: estado a cada ciclo de poll; borda/hold no consumidor).
- Chord LB+RB+Y validado no controle físico (8BitDo Ultimate 2, XInput).
- 333 testes, build Debug/Release 0/0 e smoke.

## 1.0.17 (candidato)

- Adiciona a métrica FPS ao HUD, lida do RTSS shared memory (read-only, opt-in); sem RTSS o HUD mostra "—".
- FPS validado com RTSS real (Silent Hill 2, D3D12); corrigidos o layout da entrada, o teto de cópia (16 MiB) e o uso da média de janela.
- Frame time e 1% low ficam para a próxima etapa; PresentMon/ETW experimental.
- Build Debug/Release 0/0, 332 testes e smoke.

## 1.0.16 (candidato)

- Redesenha o shell: cabeçalho com logo em bloco, regra de acento e status à direita.
- Novo **card HUD de desempenho** em linha inteira na primeira tela: ativar/desativar, configurar, estado, posição, atalho, “só durante a sessão”, chips das métricas ativas e prévia fiel do overlay.
- Reorganiza os cards em três linhas equilibradas (HUD; Automação + Display; Gamepad + Combinação + Contagem; Transição + Launchers + Parâmetros) e atualiza as ordens de foco nos três breakpoints.
- Extrai `HudText`, adiciona tokens `CouchPad.HudSurface`, `HudBorder`, `HudTrack` e `Radius.Hud`, usados também pelo overlay e pelo modal.
- Novos estilos `Border.chip`, `TextBlock.chipLabel` e `TextBlock.value.mono`.
- Build Debug/Release 0/0, **310 testes** e smoke; capturas atualizadas em 3 breakpoints × 2 idiomas.
- Instalação local validada sem elevação: App/rescue `1.0.16.0`; o toggle do card HUD criou o overlay `Desempenho` e persistiu `performanceHudEnabled`; `settings.json` restaurado por hash, tasks `Ready` e journal ausente. Instalador com 84.339.291 bytes e SHA-256 `C4D587C97ED53011CDF9BBDC2DF75F43FA947CDCFEC9B46497EFFEFD6971809B`; publicação pendente.

## 1.0.15 (candidato)

- Corrige as barras de GPU e VRAM do HUD, que usavam `CouchPad.Accent2`, token inexistente no tema. Agora usam `CouchPad.Info`.
- Barras de percentual e proporção ganham largura mínima de 2 px, para que valores baixos (1%) continuem visíveis.
- Novo teste de regressão: todo `{DynamicResource CouchPad.*}` usado no XAML precisa existir em `Themes/Tokens.axaml`.
- Build Debug/Release 0/0, **310 testes** e smoke. Correção verificada no HUD real com GPU em 1–8%.
- Instalação local validada sem elevação: App/rescue 1.0.15. HUD real abriu com GPU em 0%; em simulação, GPU 74% e VRAM 7,2/12,0 GB com as barras azuis. Tasks preservadas, journal ausente e `settings.json` restaurado por hash. Instalador com 84.333.243 bytes e SHA-256 `9DEF26147CD7B2DF66715B448B7C9E7B69BC328D605B7AB7B9A2B016D8748A6B`; publicação pendente.

## 1.0.14 (candidato)

- Adiciona o MVP do **HUD de desempenho**: CPU, CPU do jogo, GPU, RAM, VRAM, processo e resolução/refresh em uma janela flutuante.
- HUD sempre no topo, sem foco e click-through; posição, opacidade e escala configuráveis; opção de mostrar só durante a sessão.
- Combinação no controle LB+RB+Y (0,8 s), com presets; detecção de borda, debounce e cooldown.
- Card/modal de configuração com métricas selecionáveis, atalho, aparência e prévia ilustrativa.
- FPS, frame time, temperatura e integração RTSS/PresentMon ficam para as próximas fases.
- Build Debug/Release 0/0, **309 testes** e smoke. Validação em simulação (modal, HUD, sessão) e sampler real em produção com escritas desligadas.
- Instalação local validada sem elevação: App/rescue 1.0.14, HUD aberto no executável instalado com CPU/GPU/RAM/VRAM/processo/resolução; tasks preservadas. Instalador com 84.337.865 bytes e SHA-256 `A745068F7A6FA4D3A8025A706C8292B90C73D50F7EC31E35C53BAED89D7032E0`; publicação pendente.

## 1.0.13 (candidato)

- Adiciona diagnóstico explicável da identificação de TV, monitor e saída de áudio, com motivo, estado do dispositivo e confiança alta/média/baixa.
- O diagnóstico fica em um expander no card Display e não altera hardware; nomes, EDID, HDMI, ativo/disponível e associação do endpoint são mostrados no idioma atual.
- Build Debug/Release 0/0, 294 testes e smoke. Diagnóstico coberto por testes de confiança e conteúdo.
- Instalação local validada sem elevação: App/rescue 1.0.13, diagnóstico expandido por UIAutomation no executável instalado e estado de áudio ambíguo explicado sem escrita. Instalador com 84.283.279 bytes e SHA-256 `109DE17A9AF1E24AAA1000DB373B95EAB28B20C4D4F20BFC7EB707349722F373`; publicação pendente.

## 1.0.12 (candidato)

- Adiciona perfis de ambiente: cada perfil guarda TV, monitor interno e saída de áudio, com seletor, criação, renomeação e exclusão. O perfil ativo é persistido e espelhado nos campos de startup; configurações antigas migram para um perfil padrão.
- Trocar de perfil desliga a automação quando o hardware composto é diferente e exige **Aplicar configuração** para reiniciar com as novas escolhas.
- Build Debug/Release 0/0, 290 testes e smoke. Troca de perfil validada por UIAutomation com escritas de hardware desligadas.
- Instalação local validada sem elevação: App/rescue 1.0.12, tasks preservadas, abertura normal e troca Sala → Quarto no executável instalado. Instalador com 84.294.096 bytes e SHA-256 `E5DE69BFBFCB7CA8EC5F513B1070007C8D8B819F31E642C50C36C2523DA6F84A`; publicação pendente.

## 1.0.11 (candidato)

- Corrige a recuperação de display quando o Windows muda os LUIDs de adapter ou os source ids entre sessões. O snapshot do journal é reidratado pelas identidades estáveis de `DevicePath`/EDID; se a tela já está no baseline, o restore termina sem escrever.
- Adiciona `DisplaySnapshotRehydratorTests` cobrindo LUID antigo, `DevicePath` alterado com EDID/nome, extend com sources distintas, alvo conectado mas inativo, colapso de sources, ambiguidade, alvo indisponível, restauração sem escrita, aplicação com identidades atuais e rollback pelo snapshot ativo.
- Build Debug 0/0, 286 testes e smoke aprovados. Validação com o journal real de 15/11/2026: `STRICT=False`, `REHYDRATED=True`.
- Instalação local validada sem elevação; App e rescue 1.0.11, tasks preservadas, abertura sem banner e rescue sem journal retornando 0. Instalador com 84.286.297 bytes e SHA-256 `74605662FFD3437E78448AC2D0B300FBFA3B561D479E8A7D38F953715584A1EC`; publicação pendente.

## 1.0.10 (pré-release)

- Sugere TV, monitor e saída de áudio quando a identificação é clara. Permite revisar as escolhas e aplicar a configuração sem reabrir o App manualmente.
- Ordena as saídas disponíveis primeiro, indica a saída padrão e permite testar som na saída selecionada.
- Build Release 0/0, 275 testes e smoke aprovados. O probe concluiu o tom no AOC com os três papéis de áudio padrão preservados. Validação auditiva na Samsung e validação da aplicação da configuração com a versão instalada pendentes.
- Instalador Windows x64 sem assinatura Authenticode. SHA-256: `bd143958d458b95a6d8484721541ffd4043be7b3b5d627d383153a6000ae203c`.

## 1.0.9 (pré-release)

- Reformula a janela Sobre com ícone oficial, versão em destaque, descrição do aplicativo e licença MIT.
- Build Release 0/0, 272 testes e smoke aprovados. Janela conferida em português e inglês na build de simulação. Instalação desta versão pendente.
- Instalador Windows x64 sem assinatura Authenticode. SHA-256: `69698dd824fbe4f249f3c270870f829b14e4da37770488538ee912cc6c7c776f`.

## 1.0.8 (pré-release)

- Move o aviso de nova versão para o cabeçalho, em uma cápsula azul clicável ao lado do status do gamepad.
- Build Release 0/0, 272 testes e smoke aprovados. Prévia conferida com atualização fictícia em pt-BR a 1020 DIP e em inglês a 640 DIP. Foco por teclado verificado.
- Instalador Windows x64 sem assinatura Authenticode. SHA-256: `5943047e1647dd7c1ed6f1412e13fa174e228ec382448e394e5ee3276991a508`.

## 1.0.7 (pré-release)

- Adiciona ícones aos oito cards, incluindo uma TV para Display e um controle para Gamepad.
- Build Release sem avisos ou erros, 272 testes e smoke aprovados. Ícones conferidos na janela em simulação, em pt-BR, no layout de três colunas.
- Instalador Windows x64 sem assinatura Authenticode. SHA-256: `2ba5af7b43f81e14f84578f3ffd1238189bcbdf3f69637b56f2706d4e3048e78`.

## 1.0.6 (pré-release)

- Mostra um aviso de nova versão no rodapé com link para a release do GitHub.
- A consulta em segundo plano pode ser desligada. O canal estável é o padrão, com opção de incluir pré-releases.
- Build Release sem avisos ou erros, 272 testes e smoke aprovados. A confirmação visual do aviso na versão instalada ainda está pendente.
- Instalador Windows x64 sem assinatura Authenticode. SHA-256: `f5db9d3e7b515e77b7efbd1578f30f6ab676cc648d586145af23da632f0b07ae`.

## 1.0.5 (pré-release)

- Detecta o controle físico por padrão no Windows. A simulação fica disponível com `--simulate`.
- O botão Automação é liberado depois de selecionar TV, monitor e áudio e reabrir o CouchPad. Alterar os dispositivos pausa a automação.
- Build Release sem avisos ou erros, 269 testes e smoke aprovados. A primeira configuração e a transição com TV real ainda precisam de validação interativa.

## 1.0.4 (pré-release)

- Mostra o nome do controle 8BitDo Ultimate 2 ou Ultimate 2C quando o XInput informa um par de IDs reconhecido.
- Inclui correções de abertura e saída do Steam Big Picture e de fechamento da janela Big Picture do Hydra criada pela sessão.
- Inclui verificação antecipada das tarefas de recuperação no instalador e preserva registros de outras instalações na remoção.
- Build Release sem avisos ou erros, 267 testes e smoke aprovados. Ainda falta confirmar em hardware a exibição do nome e a saída do Big Picture nos cenários corrigidos.
- Instalador Windows x64 sem assinatura Authenticode. SHA-256: `87b205928969d6da98de6705f474dab7f7a4929bea2774c0dee14ce671fa74ed`.

## 1.0.0

- Instalador Windows x64 autocontido por usuário.
- Bandeja, autostart opcional, recuperação assistida e rescue no logon.
- Simulação por padrão, com controle XInput, tela e áudio reais por opção.
- Interface pt-BR/en com foco e nomes validados por UIAutomation.

Veja [notas e limitações](docs/release-notes-draft.md).
