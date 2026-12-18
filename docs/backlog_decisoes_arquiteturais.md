# Backlog e Decisões Arquiteturais — `PrototipoMove`

Este documento registra decisões arquiteturais em aberto, análises comparativas de alternativas técnicas e itens planejados para os próximos marcos do projeto.

---

## Decisão em Aberto #1 — Estratégia de Fade e Transição entre Cenas (`playFadeOutDuration` vs. Helper Local vs. Serviço Global)

### Contexto Atual
Atualmente, cada cena gerencia sua própria cortina preta (`FadeOverlay`) e suas rotinas de interpolação de alpha via `Time.unscaledDeltaTime`:
* `00_Intro.unity`: `IntroManager` possui método privado `Fade(startAlpha, endAlpha, duration)` para itens de intro e transição até `nextSceneName` (`"01_MainMenu"`).
* `01_MainMenu.unity`: `MainMenuController` possui `fadeInDuration`, `quitFadeOutDuration`, `playFadeOutDuration` e um helper privado compartilhado `FadeOverlayRoutine(startAlpha, endAlpha, duration)` reutilizado entre entrada do menu, clique em **JOGAR** e confirmação de **SAIR**.
* `PrototipoMove.unity`: ainda não possui `FadeOverlay` nem fluxo de retorno ao menu (`PauseMenu`).

À medida que novas cenas (fases jogáveis, `PauseMenu`, `LoadingScreen`) forem adicionadas, precisamos decidir se mantemos esse controle por cena ou se centralizamos em um serviço global de transição.

---

### Alternativas Técnicas Disponíveis

#### Alternativa A — Campos locais por cena + Helper privado na classe controladora *(adotada provisoriamente)*
* **Como funciona:** Cada controlador de cena (`IntroManager`, `MainMenuController`) expõe suas próprias durações no Inspector (`fadeInDuration`, `playFadeOutDuration`, `quitFadeOutDuration`) e reutiliza um método privado local (`FadeOverlayRoutine`) sobre o `FadeOverlay` da própria cena.
* **Prós:**
  * Máxima simplicidade (KISS) e zero acoplamento entre cenas ou dependência extra no `_Core`.
  * Ajuste fino independente por contexto (o fade de saída do jogo pode ser mais rápido, `0.35s`, que o de entrada em gameplay, `0.45s`).
  * Permite testar qualquer cena isoladamente no Editor sem infraestrutura global de UI.
* **Contras:**
  * Pequena duplicação do padrão de `FadeOverlay` entre cenas diferentes (`00_Intro`, `01_MainMenu`, futuras fases).
  * Quando uma cena chama `SceneManager.LoadSceneAsync(..., LoadSceneMode.Single)`, a nova cena só aparece depois do unload da anterior; se a nova cena não iniciar também com um `FadeOverlay` em `alpha = 1`, pode ocorrer um frame de corte seco (*cut*) na chegada.

#### Alternativa B — Componente reutilizável de UI por cena (`ScreenFader` em `PrototipoMove.UI`)
* **Como funciona:** Extrair a lógica de `Image fadeOverlay` + `Fade(alpha, duration)` para um `MonoBehaviour` dedicado (`ScreenFader`), colocado em um prefab simples reutilizado no `Canvas` de cada cena que precise de transição.
* **Prós:**
  * Elimina duplicação do código de fade entre `IntroManager`, `MainMenuController` e futuros controladores.
  * Continua sem depender de `DontDestroyOnLoad` ou `_Core`, mantendo baixo acoplamento.
* **Contras:**
  * Ainda exige instanciar e manter um objeto `FadeOverlay` em cada cena.
  * Não resolve sozinho a continuidade visual contínua *durante* carregamentos assíncronos longos com tela de loading ou barra de progresso.

#### Alternativa C — Serviço Global de Transição no `_Core` (`SceneTransitionService` + `Canvas` persistente)
* **Como funciona:** Um componente persistente acoplado ao `_Core` (ou criado sob demanda pelo `GameCore`) mantém um `Canvas` próprio (`SortOrder` máximo, ex.: `999`) com `FadeOverlay` único (e futuramente um painel opcional de `Loading`), expondo `TransitionToScene(string sceneName, float fadeOut, float fadeIn)`.
* **Prós:**
  * **Padrão de produção Indie/AAA para múltiplas fases:** garante fade-out na cena A → carregamento assíncrono contínuo (`LoadSceneAsync`) sem cortes → fade-in garantido na cena B, sem precisar duplicar `FadeOverlay` em nenhuma cena do jogo.
  * Centraliza trava global contra duplas transições, limpeza de `Time.timeScale`, gerenciamento de `EventSystem` durante troca de cena e futura exibição de dicas/progresso em telas de carregamento.
* **Contras e Cuidados (`_Core` / `Resources`):**
  * Como `_Core.prefab` reside em `Assets/_Project/Core/Resources/`, qualquer arte pesada referenciada dentro dele (como imagens de loading em alta resolução) ficaria permanentemente na memória desde o boot.
  * Se implementado com tela de loading rica no futuro, o ideal é manter no `_Core` apenas o overlay leve (cor sólida) ou carregar visuais de loading sob demanda / por cena aditiva, nunca pesando `_Core.prefab`.
  * Introduz um subsistema global extra que só se paga quando há múltiplas transições bidirecionais entre cenas.

---

### Recomendação Técnica para o `PrototipoMove`

| Estágio do Projeto | Melhor Escolha | Justificativa |
| :--- | :--- | :--- |
| **Agora (v5/v6 — 3 cenas, `PrototipoMove` é sandbox temporário)** | **Alternativa A** *(campos locais + `FadeOverlayRoutine` privado)* | Zero overengineering, mantém `MainMenuController` e `IntroManager` autocontidos e fáceis de ajustar no Inspector enquanto as fases definitivas ainda não existem. |
| **Quando entrarem `PauseMenu -> MainMenu` e múltiplas fases definitivas** | **Migrar para Alternativa C** *(leve, mantendo `Canvas` overlay simples em `PrototipoMove.Core`/`UI`)* | Evita configurar `FadeOverlay` em cada nova fase, garante transição suave bidirecional (`Menu <-> Fase`) e unifica `LoadSceneAsync` com trava global e `Loading` opcional. |

**Gatilho claro para reabrir esta decisão:** assim que formos implementar o fluxo de retorno ao menu pelo `PauseMenu` ou criar a primeira fase oficial fora do sandbox `PrototipoMove`.

---

## Item de Backlog #2 — `PauseMenu` com `ESC` e `Gamepad Start` *(Implementado — Arquitetura D + E Enxuto com Cache/Pool)*

### Decisão Aplicada
Adotada a arquitetura **D + E Enxuto** com cache/pool em memória no `UIRoot` persistente:
1. **`GameStateManager` + `InputManager` (`PrototipoMove.Core`):**
   * Fonte única de verdade para o estado do jogo (`Intro`, `MainMenu`, `Gameplay`, `Cutscene`, `Paused`, `Loading`), coordenando `Time.timeScale`, `Cursor.lockState`/`Cursor.visible` e alternância dos Action Maps `Player` e `UI` em [InputSystem_Actions.inputactions](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Input/InputSystem_Actions.inputactions).
   * [PlayerMovement.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/Scripts/PlayerMovement.cs) e [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/Scripts/ThirdPersonCamera.cs) consomem exclusivamente o `InputManager` (suporte nativo a Teclado/Mouse + Gamepad), eliminando o antigo conflito de `ESC` e `Space`.
2. **`UIRoot` Persistente + `EventSystem` Único + `UIStack` (`PrototipoMove.UI`):**
   * `_Core` mantém o único `EventSystem` (`InputSystemUIInputModule` ligado ao `InputSystem_Actions.inputactions`, `deselectOnBackgroundClick = false`) e o `UIRoot` (`UIManager`) com pilha LIFO (`Push`/`Pop`) e pré-aquecimento (`UIScreenRegistry.asset`) para abertura instantânea sem lag.
   * [PauseMenuController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/PauseMenuController.cs) e [ConfirmationModal.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/ConfirmationModal.cs) compartilham a mesma pilha, restaurando automaticamente foco do `EventSystem` ao retornar do modal.
3. **`SceneContext` por Cena (`PrototipoMove.Core`):**
   * `00_Intro.unity` (`Intro`), `01_MainMenu.unity` (`MainMenu`) e `PrototipoMove.unity` (`Gameplay`) declaram seu contexto inicial explicitamente via [SceneContext.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/SceneContext.cs).

---

## Item de Backlog #3 — Evolução da Camada de UI para Addressables (`com.unity.addressables`) *(Planejado para Telas Pesadas)*

### Contexto
Atualmente o `UIScreenRegistry` instancia e mantém em cache/pool no `UIRoot` as telas de alta frequência (`PauseMenu.prefab` e `ConfirmationModal.prefab`), garantindo tempo de abertura de **0ms** sem necessidade de pipeline de bundles durante a fase de produção/greybox.

### Gatilho para Adoção Futura
Instalar e integrar `com.unity.addressables` quando o projeto introduzir telas com alto peso de memória (ex.: mapas 4K, códex ilustrado, galeria ou árvores de habilidades com muitos sprites/atlases), mantendo:
* **Cache/Pool residente no `UIRoot`** para telas de resposta imediata (`PauseMenu`, modais de sistema, HUD).
* **Carregamento sob demanda via Addressables** (`AssetReferenceGameObject` + `InstantiateAsync` / `ReleaseInstance`) apenas para telas pesadas e esporádicas, plugável por um provider no `UIManager` sem reescrever `GameStateManager`, `InputManager`, `SceneContext` ou a lógica de pilha (`UIScreen`).

---

## Item de Backlog #4 — Evoluções Visuais do HUD e Prefab Oficial do Player

### Base Atual Implementada
* **Arquitetura MVP + Observer (`PrototipoMove.Player` / `PrototipoMove.UI`):**
  * Dados desacoplados em [DefaultPlayerVitals.asset](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/Configs/DefaultPlayerVitals.asset) ([PlayerVitalsConfig.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/Scripts/PlayerVitalsConfig.cs): `100 HP` / `25 Armor`).
  * Model [PlayerVitals.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/Scripts/PlayerVitals.cs) com regra de **escudo absorvente** (dano consome armadura antes do HP), eventos inteiros e reset estático em `SubsystemRegistration` (seguro para *Domain Reload* desativado).
  * Presenter [PlayerHUDController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/HUD/PlayerHUDController.cs) e View [StatBarView.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/HUD/StatBarView.cs) em Root Canvas isolado (`sortingOrder = 10`, sem `GraphicRaycaster`, zero `LayoutGroup`, texto numérico GC-free via `SetText`), visível exclusivamente quando há `PlayerVitals` ativo **e** `GameState == Gameplay` (oculto no Pause, Menus e Cutscenes).

### Próximas Evoluções Planejadas
1. **Feedbacks Visuais de Combate no `StatBarView`:**
   * Barra-fantasma de dano (*delayed damage trail*) com interpolação secundária.
   * Flash curto de impacto ao sofrer dano ou quebra de escudo (`CurrentArmor == 0`).
   * Indicador sutil de vida crítica (`HP <= 25%`) sem uso de `Animator` contínuo.
2. **Fluxo de Morte / Respawn (`PlayerVitals.OnDied`):** *(Implementado na v6 via `GameState.GameOver` + `GameOverScreenController` persistente no `UIRoot`.)*
3. **Extração do `Player` para Prefab (`Assets/_Project/Player/Prefabs/Player.prefab`):**
   * Atualmente o `Player` reside diretamente na cena sandbox `PrototipoMove.unity` com arte temporária (`Hero_Ice`). Antes de criar a primeira fase linear oficial ou ativar a troca de controle para montaria, consolidar `Player` + `PlayerMovementConfig` / `ThirdPersonCameraConfig` como prefabs e `ScriptableObjects`.

---

## Item de Backlog #5 — Sela Modular como Item de Inventário e Sistema de Montaria (`PF_Horse_Arabian`) *(Planejado)*

### Contexto Técnico Atual (`v10.1`)
* O asset [PF_Horse_Arabian.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Mounts/Horse/Prefabs/PF_Horse_Arabian.prefab) já foi estruturado no padrão profissional com **6 sub-malhas `SkinnedMeshRenderer` independentes** no mesmo esqueleto (`Horse_Body`, `Horse_Hair`, `Horse_Saddle`, `Horse_Bridle`, `Horse_Horseshoes`, `Horse_Cornea`), **`Transform` raiz em `(1, 1, 1)`** (escala `1.3447x` embutida no `ModelImporter` para evitar distorção ao acoplar o jogador), texturas 1K/512 com `MetallicSmoothness` RGBA, `4 Bones`, `CullUpdateTransforms` e `TetherRopeController` desacoplado (`SetHeadAnchor(null)` pronto para soltar a corda do poste ao montar).
* Todas as 28 animações originais (`Walk`, `Gallop`, `Jump`, `Eat`, `1–3 Idle`, etc.) estão preservadas nos masters fora de `Assets/` (`C:\Users\User\Documents\Models\Environment\Horse\`), mantendo na Unity apenas `Horse_Idle` até o início da sprint de montaria.

### Diretriz Arquitetural para Implementação Futura
1. **Sela como Item Equipável (Custo Quase Zero):** ativar/desativar `Horse_Saddle` (e futuramente trocar materiais/modelos via `ScriptableObject` de equipamento) diretamente sobre o esqueleto já instanciado — zero alocação de GC e economia de ~7.121 tris quando o cavalo estiver sem sela.
2. **Troca de Controle A Pé ↔ Montado:** desacoplar o alvo da `ThirdPersonCamera` via interface em `PrototipoMove.Core` e criar um `MountSeatAnchor` filho do osso do dorso do cavalo (mantendo raiz do cavalo em `(1, 1, 1)`).
3. **Interação com o Poste (`PF_Hitching_Post`):** acionar `TetherRopeController.SetHeadAnchor(...)` ao amarrar/soltar o cavalo no poste.
