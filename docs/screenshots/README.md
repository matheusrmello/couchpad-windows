# Screenshots oficiais — P7a

> **Histórico:** estas seis capturas são da 1.0.33, anteriores ao shell Aurora.
> Elas ainda mostram 9 cards, incluindo o card de combinação removido na D092.
> Servem como referência histórica; as capturas do Aurora (8 cards + hero)
> continuam pendentes.

- Data: 2026-11-27
- Versão exibida: `1.0.33` (candidato, pré-Aurora)
- Estado: **capturas refeitas na 1.0.33**; aceite final pendente
- Origem: build **Release** local executada com `--simulate` (não é o instalador)
- Shell: 9 cards em masonry, com card TV separado do card Display
- Simulação: display/áudio sem escrita real; seletores vazios de propósito
- Leitor de tela: validação manual ainda pendente (ver checklist)

| Arquivo | Breakpoint | Idioma |
|---|---|---|
| `p7a-3col-pt.png` | 1020 DIP, 3 colunas | pt-BR |
| `p7a-2col-pt.png` | 780 DIP, 2 colunas | pt-BR |
| `p7a-1col-pt.png` | 640 DIP, 1 coluna | pt-BR |
| `p7a-3col-en.png` | 1020 DIP, 3 colunas | inglês |
| `p7a-2col-en.png` | 780 DIP, 2 colunas | inglês |
| `p7a-1col-en.png` | 640 DIP, 1 coluna | inglês |

As seis imagens têm 812 px de altura e 1022, 782 e 642 px de largura,
respectivamente. Elas incluem a moldura visível do Windows (título e bordas),
sem a borda invisível de redimensionamento.

## Layout

- 9 cards: Automação, Display, TV, Gamepad, Combinação, Contagem regressiva,
  Transição, Launchers e Parâmetros. Resolução, taxa e escala da TV ficam no
  card **TV**, separado do card Display.
- O shell usa **masonry**: três colunas independentes (`StackPanel`), cada uma
  empilhando cards com altura natural. Um card curto não estica para igualar o
  vizinho, então não sobram corpos vazios.
- Em 3 colunas: coluna 0 com Automação, Contagem e Launchers; coluna 1 com
  Display, Gamepad e Combinação; coluna 2 com TV, Transição e Parâmetros.
- Em 2 colunas: coluna 0 com Display, Automação, Contagem e Launchers; coluna 1
  com TV, Gamepad, Combinação, Transição e Parâmetros.
- Em 1 coluna: Automação, Display, TV, Gamepad, Combinação, Contagem,
  Transição, Launchers e Parâmetros, na ordem de leitura.
- As larguras de cliente de 1020, 780 e 640 px correspondem a 3, 2 e 1 coluna
  de cards, respectivamente.
- Em 1020×780 o conteúdo usa a barra de rolagem; as capturas mostram o topo da
  tela.

## Notas

- As capturas usam settings seguros de simulação em `%TEMP%`; `AllowDisplayWrites`
  e `AllowAudioWrites` ficam desligados, com automação desativada.
- O nome do perfil de simulação acompanha o idioma: **Padrão** em pt-BR e
  **Default** em inglês.
- A seção **Perfis de ambiente** aparece no card Display, com perfil padrão,
  criação, renomeação e exclusão. O perfil ativo é o mesmo usado pelo startup.
- O card **TV** mostra resolução, taxa de atualização e escala do Windows do
  perfil ativo, além dos seletores de destino da TV e do monitor interno.
- O expander **Diagnóstico da identificação** mostra a decisão de TV, monitor
  e áudio, com motivo e confiança. As capturas o deixam recolhido; o conteúdo
  completo é validado por UIAutomation.
- O card **Parâmetros** organiza os toggles em duas colunas internas.
- A opção **Iniciar com o Windows** pode refletir a tarefa real da máquina; ela
  não executa escrita de display/áudio durante a captura.
- O tema é escuro; não há captura de tema claro.
- O ícone/janela e os assets são originais do CouchPad.
- As capturas usam a build Release de `1.0.33` em modo de simulação; o
  instalador e a publicação ainda estão pendentes.
- A validação com Narrator/NVDA não foi executada nesta máquina.

## Verificação de teclado e foco

- Caminhada de `Tab` via UIAutomation em 3 colunas (pt-BR, 16 controles) e em
  1 coluna (inglês, 18 controles). A ordem seguiu a ordem visual definida por
  `ApplyLayout` e todos os controles alcançados tinham nome acessível.
- Controles desabilitados (por exemplo, **Excluir** com um único perfil e
  **Taxa de atualização** em modo Automático) ficam fora da ordem de `Tab`.
- O foco visível e o anel de acento continuam sendo os do tema Fluent mais os
  estilos de `Themes/Controls.axaml`; a inspeção visual das seis capturas não
  encontrou corte de texto.

## Concept de redesign (não implementado)

- `couchpad-modern-concept.png` e `couchpad-modern-concept.html`: exploração
  visual com cards de vidro, tipografia mais forte, prévia da TV e diagnóstico
  em destaque. **Não representa a UI atual** e não foi implementado no App.
- `couchpad-layout-redesign.png` e `couchpad-layout-redesign.html`: proposta
  estética do shell em masonry com card TV separado, usada para revisar a
  direção visual da 1.0.24. A implementação real está nas capturas `p7a-*`.
