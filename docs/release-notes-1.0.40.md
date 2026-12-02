# CouchPad 1.0.40 — notas de release (candidato)

**Candidato local. Não publicado.** Data de preparação: 2026-12-02.

CouchPad para Windows 10 1903+ e Windows 11, x64. Distribuição por usuário, com
runtime .NET incluído, sem ativação, assinatura paga ou telemetria.

## Resumo

A 1.0.40 ajusta a distribuição dos cards do shell Aurora, compacta o card
Transição e move o plano do masonry para um helper puro e testável. Não há
mudança na lógica de display, áudio, journal ou rescue.

## Mudanças

- **Distribuição dos cards:** em 3 colunas, [Automação, Contagem, Launchers],
  [Display, Parâmetros] e [TV, Transição, Gamepad]. Em 2 colunas,
  [Automação, Display, Contagem, Gamepad] e
  [TV, Transição, Launchers, Parâmetros]. Em 1 coluna, Automação, Display, TV,
  Transição, Gamepad, Contagem, Launchers e Parâmetros.
- **Transição compacta:** modo de tela e modo de áudio ficam lado a lado quando
  a área útil do card tem `>= 360 px`; abaixo disso, empilham.
- **Hero:** o subtítulo passa a alinhar à esquerda, sob o título.
- **Plano de layout:** `MainWindowLayout.cs` concentra nomes por coluna,
  largura útil do card e limite de 360 px; `ApplyLayout` apenas move os
  controles conforme o plano. A ordem de `Tab` segue a ordem visual.
- **Testes:** 11 testes novos cobrem as três distribuições, a presença única de
  cada card e o limite de 360 px.

## Riscos conhecidos

- **Hardware/TV continuam não validados desde a 1.0.39.** A distribuição nova,
  a Transição compacta e o hero têm evidência de código, testes e capturas de
  UI, mas não de uma sessão real com TV, cabo e áudio.
- **Sem Authenticode.** Instalador, App e rescue não são assinados; o
  SmartScreen pode advertir ou bloquear conforme a política local.
- **Limites do teste de layout.** `MainWindowLayoutTests` valida o plano puro e
  a aritmética da largura, não a renderização pixel a pixel em todos os DPI. As
  capturas cobrem 1920x976, 1020x780, 780x780 e 640x640; o limite de 360 px é
  verificado por cálculo, não por interação em hardware.
- **Leitor de tela.** A ordem de `Tab` e os nomes foram medidos nos breakpoints,
  mas Narrator/NVDA completo continua pendente.

## Instalação

O instalador `CouchPad-Setup-1.0.40-win-x64.exe` instala em
`%LOCALAPPDATA%\Programs\CouchPad`, sem elevação, com atalho no menu Iniciar e
tarefa de recuperação por usuário. A desinstalação remove binários, atalho e
tarefas próprias; configurações e diagnósticos são preservados por projeto.

- Arquivo: `CouchPad-Setup-1.0.40-win-x64.exe`
- Tamanho: **84.366.785 bytes**
- SHA-256: `DC1830E7FF9A1D502AB701824AC4D52CE35AE06EC5AAEB15ABBD5973385E9D1E`
- Product version: `1.0.40+e8fa264` (App e rescue `1.0.40.0`)

Instalador gerado de worktree limpo no commit `e8fa264`.

## Validação

- Gate do QA na base `1b63b2b`: 543 testes (444 Core + 99 App), build
  Debug/Release 0 avisos/0 erros e smoke 1020/780/640 pt/en.
- `MainWindowLayoutTests` cobre as três distribuições e o limite de 360 px;
  D093 registra a distribuição aprovada e as capturas em
  `Shared/couchpad/layout-balance-captures`.
- Não executado nesta preparação: instalação, reinstalação e desinstalação do
  pacote 1.0.40; validação em TV/hardware; Narrator/NVDA.

## Suporte

Ao reportar uma falha, inclua versão, passos para reproduzir, estado da
automação e trechos relevantes do log local em `%LOCALAPPDATA%\CouchPad\logs`.
Omita informações pessoais.
