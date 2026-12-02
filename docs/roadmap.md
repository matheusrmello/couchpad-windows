# CouchPad — Roadmap

- Atualizado: 2026-12-02
- Estado atual: **1.0.40 publicada em 02/12/2026** e **1.0.41 preparada como
  candidato local, não publicado**. O shell Aurora usa a distribuição equilibrada
  de cards e o plano puro de layout; a base `5baf423` tem 547 testes (445 Core +
  102 App) e a notificação nativa de contagem regressiva habilitada por padrão,
  incluída no payload em `notifications\`. A release 1.0.40 publicada permanece
  com 543 testes (444 Core + 99 App).
- Observação de tamanho: o helper de notificações soma +41 MB ao instalador
  (40.993.075 bytes; runtime .NET e Windows App SDK self-contained). O payload
  sem PDBs removeu 6 símbolos e 105.145.496 bytes descompactados; o candidato
  1.0.41 é build local de validação.
- Publicação: 1.0.39 publicada como pré-release em 01/12/2026; 1.0.40 publicada
  como estável em 02/12/2026; 1.0.41 ainda não publicada.
- Campo: a 1.0.38 foi validada em campo só em parte; hardware/TV das versões
  pós-1.0.38 continua pendente.
- Invariantes: 100% gratuito, sem telemetria, sem admin por padrão, fail-closed.
- Referências: [notas da 1.0.41](release-notes-1.0.41.md),
  [notas da 1.0.40](release-notes-1.0.40.md),
  [fila de validação](validation-queue.md), [decisões](decisions.md) e
  [CHANGELOG](../CHANGELOG.md).

## Agora

1. **Validar a 1.0.41 em hardware/TV**: instalar, reinstalar e desinstalar em
   conta padrão; conferir ativação/restauração de display e áudio, journal,
   rescue, distribuição dos cards, Transição compacta e a notificação nativa no
   app instalado. A fila está em `docs/validation-queue.md`.
2. **Fechar a evidência de campo das versões pós-1.0.38**: a 1.0.38 foi
   validada só em parte; os fixes de restore/GDI/toggle, o shell Aurora da
   1.0.39/1.0.40 e a notificação da 1.0.41 ainda não têm sessão real com TV,
   cabo e áudio.
3. **Manter o processo de release**: CI de build/test no GitHub Actions e
   `packaging/Release.ps1` com `-DryRun`, hash e publicação explícita.

## Releases recentes

| Versão | Data | Testes | Estado | Conteúdo principal |
|---|---|---:|---|---|
| 1.0.38 | 30/11/2026 | 504 | Validada em campo só em parte; retida, não publicada | Filtro Full HD/4K e escala por modo (D091) |
| 1.0.39 | 01/12/2026 | 532 | Publicada como pré-release | Shell Aurora, remoção da combinação/`KeyChip`, restore/GDI/toggle e testes D086 |
| 1.0.40 | 02/12/2026 | 543 | Publicada como estável; 543 na publicação, 544 no código `42cdbc0` (HEAD de docs/script na época, `d5db9f4`) | Distribuição 3/2/1, Transição compacta, hero à esquerda e `MainWindowLayout` |
| 1.0.41 | 02/12/2026 | 547 | Candidato local, não publicado | Notificação nativa de contagem regressiva por padrão e helper no payload |

## Pendências de campo

- Ativação e restore de display/áudio na TV com a 1.0.39/1.0.40/1.0.41.
- Instalação, reinstalação e desinstalação do pacote 1.0.41 em conta padrão.
- Matriz de áudio em hardware para endpoint tardio e papéis distintos.
- Reconexão do watcher de gamepad com evidência independente.
- Narrator/NVDA completo e menu nativo da bandeja.
- Assinatura Authenticode, se houver decisão do usuário.

## Processo de release

- **CI:** `.github/workflows/ci.yml` roda build Debug/Release e testes
  `--no-build` em `windows-latest`. Smoke não roda no runner porque exige
  desktop interativo; ele continua sendo gate local.
- **Release:** `packaging/Release.ps1` valida árvore limpa, versão em
  `Directory.Build.props`, tag ausente, SDK e ISCC; gera bytes e SHA-256.
  `-Publish` exige `-Channel` e `gh` autenticado; `-DryRun` não altera nada.

## Próximos passos

- Validar a 1.0.41 na TV e fechar a fila de hardware.
- Rodar o CI em main e pull requests.
- Revisar README, capturas oficiais e `docs/screenshots/README.md` para a
  versão publicada.
- Exportação de diagnóstico local e modo seguro.
- Assinatura de código e winget, se aprovados.

## Adiados

- HDR.
- Atualização automática dentro do App.

## Histórico

O detalhamento de 1.0.0–1.0.37 está no [CHANGELOG](../CHANGELOG.md). A tabela
acima cobre as versões recentes; a fila preserva a evidência operacional e os
itens históricos.
