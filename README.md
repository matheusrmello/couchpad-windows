# CouchPad

Troca de tela e áudio para Windows, com recuperação segura. **100% gratuito**,
sem ativação, assinatura paga ou telemetria.

Aplicativo inspirado no comportamento do ShiftPad, implementado de forma
independente (clean-room) em Avalonia + .NET 10.

## Status

- **P0–P3 aceitas:** shell, componentes, simulação, state machine, journal e
  persistência.
- **P4 display aceita com limitação:** TvOnly/Extend, rollback, falha,
  cancelamento e watchdog em hardware; a morte dentro de `SetDisplayConfig`
  não foi comprovada e a recuperação no logon fica na P6.
- **P5 áudio aceita com limitações:** seleção e troca de endpoint, restore,
  falha/cancelamento, endpoint ausente e rescue em hardware; HDR adiado;
  endpoint tardio/papéis distintos só com fakes.
- **P6 aceita:** bandeja, autostart por tarefa, rescue no logon, recuperação
  assistida e instância única validados; tag `v0.6.0-hardware`.
- **P7a aceita:** acessibilidade, localização e seis capturas oficiais.
- **P7b validada:** instalação, reinstalação e desinstalação em conta padrão,
  com autostart e bandeja verificados.
- **Adiados:** HDR; a reconexão do watcher durante a contagem ainda carece de
  evidência independente.
- **Notificação nativa:** a contagem regressiva do Windows está habilitada por
  padrão, com o helper em `notifications\` no payload; ressalva de +41 MB no
  instalador (payload sem PDBs).

Versão `1.0.41`. Debug e Release passaram com 0 avisos, 0 erros e **547 testes**
em cada configuração. [Notas da versão](docs/release-notes-1.0.41.md).

## Instalação

Baixe o instalador e o arquivo SHA-256 na [página de releases](https://github.com/matheusrmello/couchpad-windows/releases).
Execute o `CouchPad-Setup-<versão>-win-x64.exe` da release baixada na conta que vai usar o App.
Ele inclui o runtime .NET, instala sem elevação e cria um atalho no menu Iniciar.
Consulte o SHA-256 e o resultado do teste em [Validação do instalador](docs/install-validation.md).
O instalador está sem assinatura Authenticode e pode receber um aviso do SmartScreen.

## Requisitos

- Windows 10 1903+ ou Windows 11, x64.
- .NET 10 SDK para desenvolvimento.
- Avalonia 12.1.4.

## Estrutura

```text
src/CouchPad.App/                # UI Avalonia, ViewModels, tema, i18n
src/CouchPad.Core/               # modelos, interfaces, simulação, journal
src/CouchPad.Platform.Windows/   # P/Invoke/COM de display/áudio
src/CouchPad.Rescue/             # rescue/watchdog independente
tests/CouchPad.Core.Tests/       # xunit
tests/CouchPad.App.Tests/        # composição/UI sem hardware
tools/                           # probes e instrumentos de hardware
docs/                            # decisões, specs, matrizes, screenshots
.opencode/                       # agentes e skills do OpenCode
```

## Build e testes

```powershell
$dotnet = "C:\Users\Usuario\Documents\couchpad\.build\dotnet-sdk\dotnet.exe"

& $dotnet build CouchPad.slnx -c Debug
& $dotnet test CouchPad.slnx -c Debug
& $dotnet src\CouchPad.App\bin\Debug\net10.0\CouchPad.dll --smoke
```

A escrita real de display/áudio é **opt-in** e desligada por padrão. Use apenas
com a TV conectada e o usuário presente; leia `docs/p4-runbook.md` e
`docs/p5-audio-hdr.md`.

## Funcionalidades

Na pré-release 1.0.5, o controle físico é detectado por padrão. Selecione a TV,
o monitor e a saída de áudio da TV, reabra o CouchPad e ligue **Automação**.
Para simular em desenvolvimento, execute `CouchPad.exe --simulate`.

- UI pt-BR/en com cards, controles, estados e acessibilidade.
- Simulação de display, áudio e gamepad.
- State machine com atrasos canceláveis, journal atômico e persistência.
- Display real: identificação por path/EDID, Somente TV e Estender, rollback e
  watchdog independente.
- Áudio real: seleção explícita de endpoint, troca/restore e recuperação.
- Watcher XInput opt-in, launcher Steam/Hydra Big Picture, bandeja, autostart,
  rescue no logon e recuperação assistida.
- Perfis de ambiente nomeados para alternar TV, monitor interno e saída de
  áudio entre salas/configurações.
- Diagnóstico explicável da identificação de TV, monitor e áudio, com motivo e
  confiança, sem alterar hardware.
- HDR: adiado; não declarar suportado.
- Notificação nativa da contagem regressiva: suportada e habilitada por padrão;
  helper testado visualmente no payload, com teste no app instalado pendente.

## Lacunas conhecidas

- A reconexão do watcher durante a contagem tem relato visual, mas falta
  evidência independente com timestamps/eventos.
- Dispositivos HID sem XInput estão fora do watcher atual.
- HDR adiado.
- `SetDisplayConfig` travado e certas normalizações de driver não foram
  reproduzidos; ver limitações nas matrizes.
- Narrator/NVDA completo ainda não foi executado; UIAutomation foi validado.

## Roadmap

A notificação nativa de contagem regressiva é o recurso novo da 1.0.41; não há
outro aprovado. O foco é consolidar a automação de display, áudio, gamepad e
rescue, com o histórico de decisões em
[docs/decisions.md](docs/decisions.md) e o estado em
[docs/roadmap.md](docs/roadmap.md).

## Agentes

- **OpenCode:** único agente de desenvolvimento. Atua em App, Core,
  `Platform.Windows`, UI, i18n, testes, docs, REA, instalador, assinatura e
  release.
- **Codex:** descontinuado em 2026-11-17. Perfis e handoffs antigos em
  `docs/agents/codex/` são somente históricos.
- Skills: `.opencode/skills/couchpad-*`.

## Licença

MIT. Ver [LICENSE](LICENSE).
