# REA estática — como o ShiftPad 2.2.0 identifica a TV

Data: 2026-11-27. Escopo: leitura estática do binário distribuído, sem executar o produto, sem contornar proteções e sem tráfego de ativação. Responde ao item 1 de HANDOFF §16.7.

## Identidade dos artefatos

| Artefato | Tamanho | SHA-256 |
|---|---|---|
| `ShiftPad.exe` 2.2.0 | 263.489.652 B | `bf67951644497a853ce3093ba72798b83b81b788f96770e7f049d1b6390cd032` |
| `ShiftPadRescue.exe` | 11.438.995 B | `219df12da0f873baf0f3ee745ee3d9ca3d174ac12c3f2ae4a01a82a80cb4f100` |
| `ShiftPad.dll` (membro do bundle) | 397.312 B | `27436e5e4e3fdf4e83635407ecfc34af87b81a321e1460e263ae25ec70783ff1` |

O assembly inspecionado tem MVID `2b9ae673-62d2-439f-95ce-74d270de95b9`, versão 2.2.0.0, alvo `.NETCoreApp,Version=v8.0`, implementação CIL + ReadyToRun (`ev_6f7ca56849d7f3c4cb370d8a133fd310830190084fd52e9b2d4c7d5c110f353a`). Os tokens citados abaixo são locais a essa identidade.

## Como o payload foi obtido (estático)

O instalador `ShiftPad-Setup-2.2.0.exe` (69.705.045 B, SHA-256 `0acf2a31…8282d476`) é Inno Setup 6.7.0. O `innoextract` 1.9 e o snapshot 1.10-dev não leem esse formato; o `innoextract` 1.13.0 (build Windows, SHA-256 `5700fb1e…215a59`) lê e lista o pacote sem executá-lo (`--info`/`--list`/`-e`). Foram extraídos `app\ShiftPad.exe` e `app\ShiftPadRescue.exe`; ambos conferem com os hashes já registrados. O `ShiftPad.exe` completo excede o limite de snapshot do REA (128 MiB), então o assembly gerenciado foi lido por intervalo de bytes do índice do bundle (offset 48.074.752, 397.312 B) e passou a ser o alvo da inspeção.

## Observado

### Enumeração das saídas

- `DisplayService.GetDisplaysCore` enumera adaptadores com `EnumDisplayDevices` e, para cada adaptador anexado à área de trabalho (`StateFlags & 0x4`), enumera os monitores; lê `EnumDisplaySettings` para resolução nativa, posição e frequência (`ev_f0c45363a43ed3dac6310295e009462f1b746d37f2d67dedb9be8a830a74ba4f`).
- Consulta CCD por `GetDisplayConfigBufferSizes`/`QueryDisplayConfig`, guardando as estruturas como blobs crus: `DISPLAYCONFIG_PATH_INFO` = 72 B e `DISPLAYCONFIG_MODE_INFO` = 64 B (`ev_777b436ab81aa843a36afa3446735e5a8b551835af9661df156092a3c3fa9abb`).
- Nomes amigáveis vêm de duas fontes, ambas combinadas por um identificador de monitor: a biblioteca `WindowsDisplayAPI` (`PathInfo.GetActivePaths`, `PathTargetInfo.DisplayTarget.FriendlyName`, `PathDisplaySource.DisplayName`) monta um dicionário nome GDI → nome amigável (`ev_1b5b5fd048f78f53679962a0bfc793e20809ff53eef1358e0563a568d4f9e985`); e o WMI `root\wmi` com `SELECT * FROM WmiMonitorID`, usando `InstanceName`, `UserFriendlyName` (fallback `ProductCodeID`) (`ev_f0c45363a43ed3dac6310295e009462f1b746d37f2d67dedb9be8a830a74ba4f`).

### Identificador do monitor

- `DisplayService.ExtractCoreId` normaliza o caminho de dispositivo do monitor: descarta o prefixo até `DISPLAY\`, corta no último `_` quando ele vem depois da última `\`, corta em `{`, remove `\` final e passa para maiúsculas; entrada vazia vira `UNKNOWN` (`ev_f0c45363a43ed3dac6310295e009462f1b746d37f2d67dedb9be8a830a74ba4f`).
- O identificador usado em toda a lógica é `DisplayInfo.MonitorId` = esse valor calculado sobre `DISPLAY_DEVICE.DeviceID` (`DISPLAY_DEVICE` tem `DeviceID` como string; `ev_777b436ab81aa843a36afa3446735e5a8b551835af9661df156092a3c3fa9abb`).
- `DisplayInfo` é um record com `MonitorId`, `AdapterName`, `Name`, `IsActive`, `IsPrimary`, `NativeWidth`, `NativeHeight`, `PositionX`, `PositionY`, `Frequency` — sem LUID, sem target id, sem EDID (`ev_7010c9a3cdbb640c417e19ecfba7fef0e11ea0a8a74f96fca5ad06aa38ccbab4`).
- Nome exibido, em ordem de precedência: `WmiMonitorID.UserFriendlyName` → `ProductCodeID` → nome amigável CCD do monitor → `DISPLAY_DEVICE.DeviceString` (`MonitorFallbackName`) (`ev_f0c45363a43ed3dac6310295e009462f1b746d37f2d67dedb9be8a830a74ba4f`).

### Qual tela é a "TV"

- A escolha é do usuário, na lista de monitores, e é persistida em `AppSettings.TargetDisplayId` (string, o `MonitorId`), com `TargetDisplayIndex` como legado (`ev_8bd7e7ecef07eb50fd536a7f27ba3987cdf8b752b23783bddbb9e0d1b0486eec`).
- `App.TryMigrateLegacyDisplayIndex` converte o índice antigo em `TargetDisplayId` quando a versão das configurações é < 2 (`ev_a3a5e9a3a2f1e46874d64cf9ddb742af184b31a22a33d556a161db71b765eec8`).
- Na ativação: `SaveCurrentConfig()` e depois `SwitchToTargetAsync(settings.TargetDisplayId, settings.DisplayMode)` (`ev_6e2c49590af282ab70e35a74c944021181fecbbdd624d392f508f4cb8f080589`; assinatura em `ev_363b7954551ad735bb5956ce1ef6863ecaf7377edafab80a621ef21b11826670`).
- `DisplayMode` decide o caminho (`ev_eb8231763f0fa48694152b04852c6b2daff702236f4eb1fcca1eab2322ed2152`):
  - `0` → `/extend` (rótulo "Target and primary");
  - `1` → `/clone` (rótulo "Duplicate to both screens"), com `/extend` prévio se a tela alvo estiver inativa;
  - `2` (demais) → modo "Target screen only" via `SwitchToTargetOnlyAsync`.
- Em `0` há curto-circuito: se a tela alvo existe, está ativa e é a única ativa, o método retorna sucesso sem trocar nada.
- `0` e `1` **não usam** a identidade da tela: a troca é feita por `DisplaySwitch.exe` (`/extend`, `/clone`, `/internal`, `/external`), com `WaitForExit(5000)` e código de saída 0 como sucesso (`ev_f0c45363a43ed3dac6310295e009462f1b746d37f2d67dedb9be8a830a74ba4f`).
- Somente no modo "só a tela alvo" a identidade importa (`ev_f84a7517ba28fdb541ef3e93fe82c54a8d41eb564903a5779449c326bdbd21cd`):
  1. se `target == null`, retorna falha;
  2. se houver arg em cache para aquele `MonitorId`, reaplica (com `/extend` prévio se a tela estiver inativa) e retorna;
  3. se a tela está inativa, roda `/extend` e espera 1500 ms;
  4. roda `/external`; se falhar, desiste;
  5. espera 1000 ms, relê a lista e confirma que **aquele `MonitorId`** ficou ativo; se sim, grava `/external` no cache e retorna sucesso;
  6. senão roda `/internal`, espera 500 ms, relê e confirma de novo o mesmo `MonitorId`; se sim grava `/internal`; senão registra "giving up" e falha.
- `ApplyTopologyFast` traduz o hint em `SDC_TOPOLOGY_INTERNAL|EXTERNAL|CLONE|EXTEND` e chama `SetDisplayConfig(0, null, 0, null, SDC_APPLY | topologia)`, invalidando o cache (`ev_f0c45363a43ed3dac6310295e009462f1b746d37f2d67dedb9be8a830a74ba4f`).
- Captura/restauração: `SaveCcdSnapshot` guarda os arrays crus de paths/modes em campos estáticos (`_savedPaths`, `_savedModes`) e chama `SaveHdrStates`; `TryParsePathTarget` lê, de um path de 72 B, o LUID do adaptador de destino (offsets 20 e 24) e o id do destino (offset 28) (`ev_d6cf97abfd4f2daaf22be273485f2a55878f6bb49640d390d2abc51392f9a0c4`).

## Inferido

- "Identificar a TV" = usar o `MonitorId` que o usuário escolheu, não detectar hardware. Não há, nos corpos examinados, uso de EDID, de tecnologia de saída (HDMI/DisplayPort) nem de heurística de fabricante para escolher a tela.
- Como `/extend` e `/clone` são presets de topologia do Windows, qual monitor físico entra em cada modo fica a cargo do Windows, não do ShiftPad; o ShiftPad só verifica o resultado no modo "só a tela alvo".
- O `MonitorId` é estável entre sessões porque deriva do `DISPLAY_DEVICE.DeviceID` (caminho de interface do monitor), mas mudanças de porta/adaptador podem alterá-lo — não verificado.
- Se a TV estiver desligada e o Windows não a enumerar, ela não aparece na lista e o modo "só a tela alvo" falha no passo 1; `/extend` e `/clone` continuam funcionando. Não testado em hardware.

## Desconhecido

- Regra interna do Windows/`DisplaySwitch.exe` para escolher qual monitor é "external" e "internal".
- Se há tratamento especial para TV via HDMI-CEC além de `TurnOnTvAsync`/`StandbyTvAsync` (comandos CEC observados por nome, sem análise de protocolo).
- Comportamento quando duas telas compartilham o mesmo `MonitorId` normalizado (colisão de nomes de instância).
- Qual componente chama `ApplyTopologyFast` (não rastreado nesta pergunta) e a semântica do journal do rescue (itens 4 e 5 do §16.7).

## O que isso significa para o CouchPad

- Não é preciso reproduzir "detecção de TV": basta persistir um identificador estável do monitor escolhido e verificar o resultado depois da troca. Para o CouchPad, um identificador próprio (por exemplo target path CCD ou `DeviceID` normalizado) serve, sem copiar o formato do ShiftPad.
- Trocar por preset de topologia (`DisplaySwitch.exe` ou `SetDisplayConfig` com `SDC_TOPOLOGY_*`) é suficiente para estender/duplicar; para "só a TV", é preciso confirmar por leitura de estado, com fallback explícito e falha fechada.
- Listar monitores por `EnumDisplayDevices` + `EnumDisplaySettings`, com nome amigável vindo de CCD e WMI, cobre o que o ShiftPad faz — e continua sendo API pública do Windows.

## Limitações

- Análise estática: nenhuma execução, nenhuma chamada de API observada em runtime.
- Só o assembly gerenciado foi lido; o código nativo ReadyToRun não foi desmontado, e o rescue (NativeAOT) não foi analisado nesta pergunta.
- Nomes de método e de string são observados; a ordem e as condições foram reconstruídas dos corpos CIL, sem prova de execução.
- A correspondência entre rótulos da UI e valores de `DisplayMode` é inferida pela semântica do IL.
