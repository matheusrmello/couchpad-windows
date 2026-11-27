# CouchPad — Roadmap

- Atualizado: 2026-11-27
- Estado atual: **1.0.33 (candidato, 25/11/2026)** — ativação por flags de
  topologia do Windows com fallback fornecido (D087) e verificação com
  estabilização (D086). 457 testes (75 App + 382 Core), build Debug/Release
  0/0 e smoke 1020×780 pt/en relatados pelo lead. O instalador de 25/11 foi
  instalado, mas está superseded; falta regerar, validar na TV e publicar.
- Invariantes: 100% gratuito, sem telemetria, sem admin por padrão, fail-closed
- Fila de validação: `docs/validation-queue.md`
- Decisões: `docs/decisions.md`

## Agora

1. **Regerar o instalador 1.0.33** a partir da árvore atual. O instalador de
   25/11/2026 15:49 foi construído antes dos últimos 11 arquivos (ativação por
   flags, diagnóstico e correção do fallback InternalOnly) e não serve para
   validar o comportamento atual.
2. **Validar a 1.0.33 na TV** com o instalador regerado: ativar e restaurar
   display, áudio e modo por perfil. A validação deve confirmar que a ativação
   usa o flag de topologia, cai no fallback só em 31/50/87 e deixa de reverter
   por falso negativo (D086/D087).
3. **Publicar a 1.0.33** com tag, SHA-256 e release notes. Ela acumula as
   correções de display/áudio da 1.0.30–1.0.32 e o shell masonry da 1.0.24.
   Não há release 1.0.33 publicada; a última é a `v1.0.10` (pré-release,
   13/11/2026).
4. **Fechar a evidência dos fluxos de automação** na 1.0.33: ativação e
   restauração pelo gamepad, journal `pending`/`active`/limpeza, rescue e
   `display-diagnostics.log`, conforme `docs/validation-queue.md`.

## Candidatos 1.0.21–1.0.33

| Versão | Mudança principal | Testes | Estado documentado |
|---|---|---:|---|
| 1.0.21 | Resolução, taxa e escala da TV por perfil (D082) | 358 | Instalado em 18/11; lista validada; aplicação real na TV pendente |
| 1.0.22 | Modo Automático limpa resolução/refresh e preserva a escala | 358 | Instalado em 23/11; perfil 1080p60; publicação pendente |
| 1.0.23 | Mescla modos GDI do Windows ao EDID; resumo “Tela atual” | 360 | Instalado em 23/11; perfil 4K60; publicação pendente |
| 1.0.24 | Shell masonry, card TV separado e Parâmetros em 2 colunas (D083) | 360 | Instalado em 23/11; layout e resize validados; publicação pendente |
| 1.0.25 | Mostra o erro real da automação e aguarda a TV antes do modo | 360 | Sem registro de instalação; validação na TV pendente |
| 1.0.26 | Escala da TV best-effort quando falta o perfil de DPI | 360 | Sem registro de instalação; validação na TV pendente |
| 1.0.27 | Prefere o adaptador ativo da TV ao aplicar modo | 360 | Sem registro de instalação; validação na TV pendente |
| 1.0.28 | EDID como fonte de verdade e erros de display tipados (D084) | 396 | Sem registro de instalação; validação na TV pendente |
| 1.0.30 | EDID consultivo, erros localizados, escrita só no adaptador ativo e áudio por nome (D084/D085) | 415 | Sem registro de instalação; validação na TV pendente |
| 1.0.31 | Bootstrap da identidade de áudio da TV pelo nome do display | 421 | Sem registro de instalação; validação na TV pendente |
| 1.0.32 | Re-ancora a baseline de hardware quando o endpoint é re-resolvido | 422 | Sem registro de instalação; validação na TV pendente |
| 1.0.33 | Ativação por flags de topologia com fallback 31/50/87 (D087), fallback InternalOnly restrito ao monitor interno, diagnóstico JSONL e verificação com estabilização (D086) | 457 | Instalador de 25/11 instalado e superseded; regerar antes da TV; publicação pendente |

Não há entrada para `1.0.29` no `CHANGELOG.md`; o intervalo documentado é
`1.0.28` → `1.0.30`.

## HUD de monitoramento — removido (D081)

A feature de HUD (CPU, CPU do jogo, GPU, RAM, VRAM, processo, resolução/refresh
e FPS) foi removida na 1.0.20 por decisão D081. Saíram o overlay, o modal, o
card, o chord, o sampler PDH, a integração RTSS e as settings
`performanceHud*`.

- O shell volta a 8 cards e o produto retorna ao foco em automação de display,
  áudio, gamepad e rescue.
- D078 (HUD aprovado) e D080 (FPS via RTSS) ficam superseded; a dependência
  opcional do RTSS e o P/Invoke de PDH/registro também saíram.
- O histórico da feature continua no `CHANGELOG.md` e nos itens 11–15 de
  `docs/validation-queue.md`, marcados como removidos.
- A feature não volta sem nova decisão registrada em `docs/decisions.md`.

## Modo e escala da TV — 1.0.21 (D082)

Cada perfil de ambiente pode definir resolução, taxa de atualização e escala do
Windows da TV. Os modos são lidos do EDID do display (`Automation`/`native`),
aplicados por `ChangeDisplaySettingsEx` com validação e rollback, e a escala por
monitor usa `PerMonitorSettings\DpiValue`. A UI fica no card Display, com opção
“Automático” que mantém o comportamento anterior.

- Validado no executável instalado: lista de resoluções, taxas e escalas.
- O comportamento atual foi ampliado pelas correções 1.0.23–1.0.33: EDID
  consultivo, identidade de áudio por nome e verificação com estabilização
  (D084–D086).
- Pendente: aplicação real na TV e restauração ao desconectar.

## Ativação por topologia — 1.0.33 (D087)

A ativação tenta primeiro o flag de topologia do Windows correspondente ao modo
(`SDC_TOPOLOGY_EXTERNAL/INTERNAL/EXTEND/CLONE`), o mesmo mecanismo do Win+P. Só
usa a configuração fornecida quando o driver responde 31, 50 ou 87; outros
códigos são falha real. No fallback, a proposta é derivada do snapshot ativo,
preservando os mode records aceitos; sem base com modos, mantém o caminho
anterior. No fallback de `InternalOnly`, mantém apenas o monitor interno; antes
o arranjo podia cair em clone/extensão. O restore continua no par fornecido
(0x60/0xA0). O diagnóstico grava JSONL local em
`%LOCALAPPDATA%\CouchPad\logs\display-diagnostics.log`, best-effort, sem PII.

- Evidência: build Debug/Release 0/0, 457 testes e smoke em 27/11/2026
  (relatado pelo lead); validação na TV pendente.

## Evidência desta atualização

- **Observado nos arquivos:** versão `1.0.33` em `Directory.Build.props`,
  `CHANGELOG.md` e `HANDOFF.md`; D086 e D087 em `docs/decisions.md`; capturas
  oficiais ainda em `1.0.24`; README ainda em `1.0.0`/`1.0.10`.
- **Observado no GitHub (27/11/2026):** a última release publicada é a
  `v1.0.10`, pré-release de 13/11/2026; não há release 1.0.33.
- **Relatado pelo lead (27/11/2026):** 457 testes (75 App + 382 Core), build
  Debug/Release 0/0 e smoke 1020×780 pt/en. Instalador de 1.0.33 em
  `artifacts/installer-1.0.33/881a167c.../output/`, 80,4 MB, SHA-256
  `E0EA0CE0292BD04DF5C088723B799DCD4A3D43BB206B842880F829C87855D493`,
  instalado às 15:51 com App/rescue 1.0.33.0.
- **Inferido:** os 11 arquivos não commitados, escritos depois do build das
  15:49, somam 33 testes sobre os 424 do instalador; por isso ele está
  superseded e a TV exige instalador regerado.
- **Desconhecido:** resultado real da ativação/restauração na TV e se o falso
  negativo de topologia ainda ocorre com outra TV ou cabo.
- **Não verificado:** não reexecutei build, testes ou smoke; os números são o
  relato do lead.

## Próximos passos

- Regerar o instalador 1.0.33 e validar na TV antes de publicar.
- Evidência independente da reconexão do watcher durante a contagem.
- Matriz de áudio em hardware para endpoint tardio e papéis distintos.
- Suporte a controles HID sem XInput.
- Seleção automática de perfil pela TV conectada.
- Exportação de diagnóstico local e modo seguro.
- CI de build/test/instalador, assinatura de código e winget.
- Atualizar README, notas de release, capturas oficiais e o índice de
  screenshots para a versão publicada.

## Adiados

- HDR.
- Notificações nativas do Windows.
- Atualização automática dentro do App.
