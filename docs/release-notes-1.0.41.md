# CouchPad 1.0.41 — notas de release (candidato)

**Candidato local. Não publicado.** Data de preparação: 2026-12-02.

CouchPad para Windows 10 1903+ e Windows 11, x64. Distribuição por usuário, com
runtime .NET incluído, sem ativação, assinatura paga ou telemetria.

## Resumo

A 1.0.41 leva a notificação nativa de contagem regressiva ao instalador. O banner
aparece na ativação e na restauração, com barra de progresso, é removido ao
aplicar ou cancelar e fica habilitado por padrão. O helper roda isolado; uma
falha do toast não bloqueia a automação. A contagem na janela continua ativa.

## Mudanças

- **Notificação de contagem regressiva:** banner nativo do Windows com título,
  texto localizado e barra de progresso durante a espera; atualização a cada
  segundo e remoção ao aplicar ou cancelar.
- **Habilitada por padrão:** a flag experimental sai das listas de flags e do
  caminho de produção; o App inicia o helper automaticamente.
- **Helper isolado:** `CouchPad.Notifications.Windows.exe` é um processo à parte;
  falha, atraso, bloqueio ou descarte da notificação não impede nem altera a
  automação.
- **Payload do instalador:** o `packaging/Build-Installer.ps1` publica o helper
  explicitamente em `notifications\` (Release/`win-x64` self-contained, mesma
  versão do produto) e falha se o EXE ou o ícone faltarem. O App resolve o
  helper em `notifications\` relativo ao seu diretório base.
- **Correções no fluxo do toast:** título sem duplicação, progresso atualizado e
  retrigger serializado; o teste visual do assistente cobre banner, progresso,
  remoção e retrigger.
- **Testes e documentação:** 547 testes (445 Core + 102 App); D094, README,
  roadmap, fila de validação, ui-spec e checklist de a11y sincronizados.

## Riscos conhecidos

- **Tamanho do instalador:** o helper self-contained soma 57.720.000 bytes
  (+57,7 MB; 84.366.785 → 142.086.785), por causa do
  runtime .NET e do Windows App SDK self-contained, incluindo `onnxruntime`,
  `DirectML` e recursos MUI (aprox. 203 MiB em 495 arquivos).
- **Banner depende do Windows:** Focus Assist (Assistente de Foco), notificações
  desativadas para o app ou políticas locais podem ocultar o toast sem afetar a
  automação. O teste no app instalado continua pendente.
- **Hardware/TV:** não há validação nova de display/áudio nesta versão; o campo
  segue pendente desde a 1.0.38/1.0.40.
- **Sem Authenticode:** instalador, App e rescue não são assinados; o SmartScreen
  pode advertir ou bloquear conforme a política local.
- **Identidade da notificação:** o registro do helper é por usuário; uma
  instalação por outra conta ou um perfil sem o registro pode não mostrar o
  banner, sem impacto na automação.

## Instalação

O instalador `CouchPad-Setup-1.0.41-win-x64.exe` instala em
`%LOCALAPPDATA%\Programs\CouchPad`, sem elevação, com atalho no menu Iniciar e
tarefa de recuperação por usuário. A desinstalação remove binários, atalho e
tarefas próprias; configurações e diagnósticos são preservados por projeto.

- Arquivo: `CouchPad-Setup-1.0.41-win-x64.exe`
- Tamanho: **142.086.785 bytes**
- SHA-256: `D5BEC466D86810D115AB95AFE27471B7986A5D4355700C2CD2FC8D5B6940CA64`
- Product version: `1.0.41+3a30f50` (App, rescue e helper `1.0.41.0`)

Instalador gerado de worktree limpo no commit `3a30f50`.

## Validação

- Gate no commit `3a30f50`: 547 testes (445 Core + 102 App), build Debug/Release
  0 avisos/0 erros e smoke 1020/780/640 pt/en.
- Helper executado direto do payload por 10 s: banner exibido e presente na
  Central (`SHOWN`, `PRESENT=True`), removido ao final (`REMOVED`).
- Não executado nesta preparação: instalação, reinstalação e desinstalação do
  pacote 1.0.41; validação em TV/hardware; Narrator/NVDA.

## Suporte

Ao reportar uma falha, inclua versão, passos para reproduzir, estado da
automação e trechos relevantes do log local em `%LOCALAPPDATA%\CouchPad\logs`.
Omita informações pessoais.
