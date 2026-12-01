# CouchPad 1.0.39 — notas de release (candidato)

**Candidato local. Não publicado.** Data de preparação: 2026-12-01.

CouchPad para Windows 10 1903+ e Windows 11, x64. Distribuição por usuário, com
runtime .NET incluído, sem ativação, assinatura paga ou telemetria.

## Resumo

A 1.0.39 reúne a primeira passada do shell Aurora, a remoção do card de
combinação e do controle `KeyChip`, e os fixes de restore, re-resolução GDI e
toggle durante `Applying` sobre a base validada da 1.0.38.

## Mudanças

- **Shell Aurora:** hero full-width com título/subtítulo de estado e o único
  toggle “Ouvindo gamepad”; superfícies de vidro, borda translúcida, raio maior,
  sombra e brilhos radiais estáticos; entrada por fade de 200 ms com stagger de
  24 ms.
- **Cabeçalho:** marca, idioma, pill de estado e aviso de atualização no topo;
  em largura estreita as ações quebram para uma segunda linha. O idioma sai do
  rodapé.
- **Cards:** 8 cards em masonry 3/2/1 em 1020/780/640 — Automação, Display, TV,
  Gamepad, Contagem, Transição, Launchers e Parâmetros. O card de combinação e o
  controle `KeyChip` foram removidos; as chaves `section.combo`/`combo.*` saem
  dos catálogos e entram as chaves `hero.*`, com 245 chaves em cada idioma.
- **TV:** com resolução Automática, a taxa de atualização mostra o item
  “Automático” explícito em vez de uma caixa vazia; com um modo concreto, a
  lista continua só com as taxas reais.
- **Restore/VerifySnapshot:** polling com janela de estabilização, deadline
  fail-closed, revalidação do gate de rescue a cada iteração e waits
  canceláveis. Journal e rollback continuam cobertos por testes.
- **GDI:** a re-resolução segue o rename `DISPLAYn` e fica limitada a uma
  tentativa por intervalo, sem spin até o deadline; o cancelamento durante o
  poll e o rollback têm regressão.
- **Toggle:** permanece desabilitado durante `Applying` e reabilita após
  `Active`/`Error`; `SyncAutomation` durante o apply tem teste próprio.
- **Testes D086:** fencing do poll de topologia, decisão incerta e rescue são
  exercitados nos testes de display.
- **Documentação:** `docs/ui-spec.md`, checklist de a11y, `docs/codebase-map.md`,
  D092, fila de validação e estas notas foram sincronizados.

## Riscos conhecidos

- **Hardware/TV não validados nesta versão.** Os fixes pós-1.0.38 e o shell
  Aurora têm evidência de código, testes e medições de UI, mas não de uma
  sessão real com TV, cabo e áudio.
- **DPI 125% medido sem hardware.** A medição foi feita em janelas lógicas de
  640 e 1020 (800x800 e 1275x975 físicas), sem TV; o comportamento pode variar
  em um display real.
- **`WaitForPoll` bloqueia thread/lock.** `VerifySnapshot` pode segurar o
  `_writeGate` e o lock de mutação por até 6 s. É cancelável, mas não
  assíncrono; se o caminho rodar na thread de UI, a janela pode congelar.
- **Rollback com token default.** O restore do baseline continua após
  cancelamento para não deixar a máquina em topologia falha; isso pode somar
  até 6 s. A decisão incerta ainda interrompe o rollback pelo gate.
- **Sem Authenticode.** Instalador, App e rescue não são assinados; o
  SmartScreen pode advertir ou bloquear conforme a política local.

## Instalação

O instalador `CouchPad-Setup-1.0.39-win-x64.exe` instala em
`%LOCALAPPDATA%\Programs\CouchPad`, sem elevação, com atalho no menu Iniciar e
tarefa de recuperação por usuário. A desinstalação remove binários, atalho e
tarefas próprias; configurações e diagnósticos são preservados por projeto.

- Arquivo: `CouchPad-Setup-1.0.39-win-x64.exe`
- Tamanho: **84.369.091 bytes**
- SHA-256: `2D3E71A9A50966A1E8806FA7D5E3F36964EE8B45D89914A42DBE07DE7D4C32D4`
- Product version: `1.0.39+40481e3` (App e rescue `1.0.39.0`)

Instalador gerado de worktree limpo no commit `40481e3`.

## Validação

- Gate do QA na base: 532 testes (444 Core + 88 App), build Debug/Release
  0 avisos/0 erros, smoke 1020/780/640 pt/en e i18n 245/245.
- Medições de UI do Aurora: escala 125% em 640 e 1020 lógicos; ordem de `Tab`
  nos três breakpoints; contrastes medidos (subtítulo 6,91:1, hint 6,66:1,
  secundário no rodapé 7,49:1, pill neutro 6,17:1, pill ativo e botão primário
  6,05:1, warning 8,11:1, danger 4,62:1, borda do switch 4,41:1).
- Não executado nesta preparação: instalação, reinstalação e desinstalação do
  pacote 1.0.39; validação em TV/hardware; Narrator/NVDA.

## Suporte

Ao reportar uma falha, inclua versão, passos para reproduzir, estado da
automação e trechos relevantes do log local em `%LOCALAPPDATA%\CouchPad\logs`.
Omita informações pessoais.
