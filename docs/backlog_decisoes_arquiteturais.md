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

## Item de Backlog #2 — `PauseMenu` com `ESC` nas Cenas de Gameplay

### Escopo Planejado
1. **Desacoplar `ESC` e trava de cursor da câmera:**
   * Atualmente [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/Scripts/ThirdPersonCamera.cs) lê `Keyboard.current.escapeKey` e gerencia `Cursor.lockState` no `LateUpdate()`.
   * Mover essa responsabilidade para um controlador de fluxo/pause da cena de gameplay (ou serviço de Input), evitando conflito entre destravar o cursor e abrir o menu de pausa.
2. **Estrutura da UI de Pausa:**
   * Criar `PauseMenuController` (ou `PauseMenu`) usando `UIPanel` para abrir/fechar com `ESC` (ou botão `Start`/Menu do controle via Action `Cancel`/nova Action `Pause` no `InputSystem_Actions.inputactions`).
   * Pausar/retomar simulação de forma limpa (`Time.timeScale = 0f` ao pausar, restaurando `1f` ao retomar ou trocar de cena), mantendo animações de UI em `Time.unscaledDeltaTime`.
   * Reutilizar [ConfirmationModal.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/ConfirmationModal.cs) / [ConfirmationModal.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/Prefabs/ConfirmationModal.prefab) para confirmar ações destrutivas:
     * **"Voltar ao Menu Principal"** (com campo serializado `[SerializeField] private string mainMenuSceneName = "01_MainMenu";` no Inspector).
     * **"Sair do Jogo"** (oculto em consoles via `GameCore.CanQuitApplication`, encerrando via `GameCore.RequestQuit()`).
3. **Checklist de Regressão ao implementar:**
   * Garantir que ao sair do Gameplay para o `01_MainMenu`, `Time.timeScale` volte a `1f`, `Cursor.lockState` volte a `CursorLockMode.None`, `Cursor.visible = true` e o foco inicial retorne ao `MainMenuController`.
