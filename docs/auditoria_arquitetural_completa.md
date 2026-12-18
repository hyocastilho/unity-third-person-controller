# Auditoria Arquitetural e Técnica Completa — `PrototipoMove` (Unity 6.3 URP)

**Versão do Documento:** 2.1 — Consolidação Pós-`v10` (Cenário Stylized PBR, Áudio UI, Cavalo Árabe 1K e Blindagem "Modelo Ouro")  
**Base Auditada:** Pós-`v10` (`161ee33` + Consolidação `v10.1` — Etapas A e B)  
**Engine / Pipeline:** Unity `6000.3.30f1` · Universal Render Pipeline (`17.3.0`, Forward+ com *SRP Batcher* e *GPU Resident Drawer = InstancedDrawing*) · Input System (`1.20.1`) · uGUI / TextMeshPro (`2.0.0`) · Unity Pipeline (`1.0.1`)  
**Console Ground Truth (Unity Editor ao vivo):** `compilationFailed: false` · `consoleErrors: 0` · `consoleWarnings: 0`  
**Escopo Auditado:** 100% dos **34 scripts C#**, **3 cenas** (`00_Intro`, `01_MainMenu`, `PrototipoMove`), **Prefabs de Core/UI/Inimigos/Ambiente Stylized PBR/Montaria**, **ScriptableObjects**, `Packages/manifest.json`, `ProjectSettings`, `.gitignore` e `.gitattributes`.

> [!IMPORTANT]
> **Objetivo deste Documento:** Servir como referência técnica viva do `PrototipoMove`, separando com precisão:
> 1. **O que evoluiu** desde a primeira auditoria (`v5`) até agora;
> 2. **O retrato exato do que temos hoje** (arquitetura, pastas, Hierarchies, Inspectors, Prefabs e decisões C# aprovadas);
> 3. **O que devemos corrigir e melhorar** (fundamentado na documentação oficial do Unity 6 e padrões Indie/AAA) para consolidar o projeto como um **Modelo Ouro de Pré-Projeto**;
> 4. **O roteiro de execução** organizado em pacotes seguros de implementação.

---

# BLOCO 1 — EVOLUÇÃO DO PROJETO: DO QUE TINHA ANTES (`v5`) PARA O QUE TEMOS AGORA

## 1.1 Comparativo Direto de Escala e Maturidade

| Dimensão | Auditoria Inicial (`v5`) | Estado Atual (Pós-`v6` / `279e91e`) | Evolução Alcançada |
| :--- | :--- | :--- | :--- |
| **Scripts C# Autorais** | `13` scripts | **`31` scripts** | +18 scripts modulares cobrindo Estado, Input, UI Stack, HUD MVP, Combate 3D e IA de teste. |
| **Prefabs do Projeto** | `3` (`_Core`, `Wall`, `Barrier`) | **`9` Prefabs** | Adicionados `PauseMenu`, `ConfirmationModal`, `GameOverScreen`, `PlayerHUD`, `Enemy_Fire` e `Enemy_Rock`. |
| **ScriptableObjects** | `1` (`DefaultGameSettings`) | **`5` ScriptableObjects** | Adicionados `UIScreenRegistry`, `DefaultPlayerVitals`, `Enemy_FireConfig` e `Enemy_RockConfig`. |
| **Loop de Jogo** | Quebrado (`PrototipoMove` fora do Build, botões do menu só com `Debug.Log`) | **Loop Vertical Completo** | `00_Intro` → `01_MainMenu` → `PrototipoMove` → Vitória (`DemoEndTrigger`), Pausa (`PauseMenu`), Morte (`GameOverScreen`) e Saída limpa (`GameCore.RequestQuit`). |
| **Sistema de Entrada** | Teclas físicas hardcoded (`Keyboard.current`/`Mouse.current`) e `Escape` preso na câmera | **`InputManager` Centralizado** | Action Maps `Player` e `UI` alternados automaticamente pelo `GameStateManager`, com suporte nativo a Teclado/Mouse + Gamepad. |
| **Infraestrutura de UI** | `EventSystem` duplicado por cena (`DeselectOnBackgroundClick = 1`) e sem pilha de telas | **`UIRoot` + `EventSystem` Único + `UIStack` LIFO** | Cache/pool residente (abertura em 0ms), pré-aquecimento adiado para fora da `00_Intro` e restauração automática de foco para teclado/controle. |
| **Controle de Versão** | `.gitignore` incompleto (`*.slnx` rastreado) e avisos constantes de `LF/CRLF` | **Git Padrão de Estúdio** | `.gitignore` completo para Unity 6 e `.gitattributes` unificando YAML/código em `LF` e blindando binários. |

---

## 1.2 Status de Resolução dos Problemas da Auditoria Anterior (`E.1` a `E.11`)

| ID Anterior | Problema na `v5` | Status Atual | Como Foi Resolvido / O Que Resta |
| :---: | :--- | :---: | :--- |
| **E.1** | `PrototipoMove.unity` desabilitada no Build Settings e `MainMenuController` desconectado | **RESOLVIDO** | Cena habilitada (`enabled: 1`) em [EditorBuildSettings.asset](file:///c:/Users/User/Documents/Unity/PrototipoMove/ProjectSettings/EditorBuildSettings.asset#L14-L16) e transições assíncronas conectadas. |
| **E.2** | Perda total de foco de teclado/controle no menu ao clicar no fundo (`DeselectOnBackgroundClick: 1`) | **RESOLVIDO** | `EventSystem` único movido para [_Core.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Resources/_Core.prefab#L78) com `m_DeselectOnBackgroundClick: 0`. |
| **E.3** | `ThirdPersonCamera` ignora `cameraSensitivity` e `invertYAxis` do `SettingsManager` | **PENDENTE** | Continua desconectado (reclassificado no **Bloco 3 — Alto #2**). |
| **E.4** | `CapsuleCollider` estáticos sem `Rigidbody` nos ossos animados de `Pack_Heros` | **MITIGADO / PENDENTE** | Como `Pack_Heros` é arte temporária e as queries de câmera/combate filtram exclusivamente a Layer `6 (Environment)`, não causa bugs funcionais hoje, mas os 14 colisores por esqueleto continuam ativos na Layer `Default` (**Bloco 3 — Baixo #8**). |
| **E.5** | `InputSystem_Actions.inputactions` fora de `_Project` e ignorado por código e UI | **RESOLVIDO** | Movido para `Assets/_Project/Core/Input/`, integrado ao `InputManager` e ao `InputSystemUIInputModule` do `_Core`. *(Resta apenas ajustar a flag Project-wide Actions do Unity 6 — **Bloco 3 — Médio #4**).* |
| **E.6** | Loop aéreo no pulo e oscilação de `!IsGrounded` em rampas/escadas | **RESOLVIDO** | `PlayerAnimator` recebeu `airborneGraceTime = 0.12s`, `IsGrounded` default `true`, Coyote Time (`0.10s`), Jump Buffer (`0.12s`), estado `Ice_Death` sem loop e rampa física invisível na escada (`Stairs_Ramp_Collider`). |
| **E.7** | `Far Clip = 25m`, `Near Clip (0.3) > cameraRadius (0.25)` e colisão atravessando teto | **RESOLVIDO** | `Near = 0.1m`, `Far = 250m`, Fog `40–110m`, `SmoothDamp` vertical independente e anti-penetração em 4 estágios (`OverlapSphereNonAlloc` zero-GC) em [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/Scripts/ThirdPersonCamera.cs#L266-L411). |
| **E.8** | Quebras de linha `\n` extras desalinhando `JOGAR` e `CRÉDITOS` em `01_MainMenu` | **RESOLVIDO** | Textos limpos e alinhados em `01_MainMenu.unity`. |
| **E.9** | `MainMenuController` contornando `UIPanel` | **PARCIAL** | `MainMenuController` agora usa `UIPanel` para `MenuContainer`, mas manteve um `ConfirmationModal` local duplicado fora da `UIStack` (**Bloco 3 — Alto #1**). |
| **E.10** | Pivô do `Player` na cintura (`y = 1.0`), sem `Tag: Player`, sem `Player.prefab` e `Floor` com `MeshCollider` | **PARCIAL** | Pivô corrigido para os pés (`y = 0`, `center = 0,1,0`, `radius = 0.35`) e `Tag: Player` aplicada! Resta extrair `Player.prefab`, trocar `MeshCollider` do `Floor` e marcar `Static` (**Bloco 3 — Médio #6 e Baixo #8**). |
| **E.11** | `00_Intro` vulnerável a spikes de boot, falta de reset em singletons e `.gitignore` incompleto | **QUASE TOTAL** | `.gitignore`/`.gitattributes` resolvidos; `00_Intro` blindada (prewarm de UI adiado para fora de `Intro`, reset de `AudioListener.pause = false` em `GameCore.Awake`, espera de 1 frame pós-`Prepare` para WMF/Direct). Resta padronizar `SubsystemRegistration` nos singletons do `Core` (**Bloco 3 — Médio #5**). |

---

# BLOCO 2 — O QUE TEMOS HOJE (RETRATO EXATO DA ARQUITETURA ATUAL)

## 2.1 Topologia Arquitetural Atual

```mermaid
flowchart TD
    Boot["CoreBootstrapper (BeforeSceneLoad)"] -->|"Resources.Load('_Core')"| Core["_Core (DontDestroyOnLoad)"]

    subgraph CorePrefab ["_Core (Persistente)"]
        GC["GameCore"] --> FRM["FrameRateManager"]
        GC --> SM["SettingsManager"]
        GC --> IM["InputManager"]
        GC --> GSM["GameStateManager"]
        GC --> UIM["UIManager (UIRoot)"]
        ES["EventSystem Único (InputSystemUIInputModule)"]
    end

    SM -->|"Fábrica"| GSC["DefaultGameSettings.asset"]
    SM <-->|"JSON"| SAVE["persistentDataPath/settings.json"]
    IM -->|"Action Maps: Player / UI"| IAA["InputSystem_Actions.inputactions"]
    ES --> IAA
    GSM -->|"Alterna Maps, Cursor e TimeScale"| IM
    UIM -->|"Catálogo Cache/Pool"| REG["UIScreenRegistry.asset"]
    UIM -->|"Stack LIFO"| SCREENS["PauseMenu / ConfirmationModal / GameOverScreen"]
    UIM -->|"Root Canvas Isolado (Order 10)"| HUD["PlayerHUDController + StatBarView"]

    subgraph Scenes ["Fluxo de Cenas (SceneContext em Todas)"]
        S0["00_Intro.unity (State: Intro)"] -->|"LoadScene"| S1["01_MainMenu.unity (State: MainMenu)"]
        S1 -->|"LoadSceneAsync"| S2["PrototipoMove.unity (State: Gameplay)"]
    end

    subgraph Gameplay ["PrototipoMove.unity"]
        PM["PlayerMovement"] --> CC["CharacterController"]
        PA["PlayerAnimator"] --> PM
        PV["PlayerVitals (IDamageable)"] -->|"Config"| PVC["DefaultPlayerVitals.asset"]
        TPC["ThirdPersonCamera"] --> PM
        EN["TestEnemyController (Fire / Rock)"] -->|"Config"| EC["EnemyConfig.asset"]
        EN -->|"3D LoS + Cone + SphereCast"| CVU["CombatValidationUtility"]
        EN -->|"ApplyDamage"| PV
        DET["DemoEndTrigger"] -->|"ShowConfirmation"| UIM
    end

    PV -->|"OnHealthChanged / OnArmorChanged"| HUD
    PV -->|"OnDied -> GameState.GameOver"| UIM
    S1 -. "DUPLICIDADE: Usa ConfirmationModal local!" .-> S1
    SM -. "DESCONECTADO: cameraSensitivity / invertYAxis" .-x TPC
```

---

## 2.2 Estrutura Atual de Pastas em `Project` (`Assets/`)

Toda a produção autoral encontra-se isolada dentro de `Assets/_Project/` seguindo organização **Feature-Based**:

```text
Assets/
├── _Project/
│   ├── Art/
│   │   ├── Materials/          (M_Demo_Accent.mat, M_Graybox_Floor.mat)
│   │   └── Textures/           (T_Graybox_Grid_Dark.png)
│   ├── Camera/
│   │   ├── Configs/            [VAZIA — aguardando ThirdPersonCameraConfig]
│   │   └── Scripts/            (ThirdPersonCamera.cs)
│   ├── Core/
│   │   ├── Configs/            (DefaultGameSettings.asset, UIScreenRegistry.asset)
│   │   ├── Input/              (InputSystem_Actions.inputactions)
│   │   ├── Prefabs/            [VAZIA — _Core.prefab reside em Resources/]
│   │   ├── Resources/          (_Core.prefab)
│   │   └── Scripts/            (12 scripts: CoreBootstrapper, GameCore, FrameRateManager,
│   │                            SettingsManager, SettingsData, GameSettingsConfig,
│   │                            InputManager, GameState, GameStateManager, SceneContext,
│   │                            IDamageable, CombatValidationUtility, DemoEndTrigger*)
│   ├── Enemies/
│   │   ├── Animations/         (Enemy_Fire_AC.controller, Enemy_Rock_AC.controller)
│   │   ├── Configs/            (Enemy_FireConfig.asset, Enemy_RockConfig.asset)
│   │   ├── Prefabs/            (Enemy_Fire.prefab, Enemy_Rock.prefab)
│   │   └── Scripts/            (EnemyConfig.cs, TestEnemyController.cs)
│   ├── Environment/            (Barrier_Prefab.prefab, Wall_Prefab.prefab)
│   ├── Interactables/          [VAZIA — DemoEndTrigger.cs está em Core/Scripts/]
│   ├── Player/
│   │   ├── Animations/         (Player_AC.controller)
│   │   ├── Configs/            (DefaultPlayerVitals.asset)
│   │   ├── Prefabs/            [VAZIA — Player ainda instanciado direto na cena]
│   │   └── Scripts/            (PlayerMovement.cs, PlayerAnimator.cs,
│   │                            PlayerVitals.cs, PlayerVitalsConfig.cs)
│   ├── Scenes/                 (00_Intro.unity, 01_MainMenu.unity, PrototipoMove.unity)
│   ├── Settings/               (PC_RPAsset, PC_Renderer, Mobile_RPAsset, Mobile_Renderer,
│   │                            DefaultVolumeProfile, SampleSceneProfile, URPGlobalSettings)
│   └── UI/
│       ├── HUD/                (PlayerHUDController.cs, StatBarView.cs, Prefabs/PlayerHUD.prefab)
│       ├── Intro/              (IntroManager.cs, Media/PsStudio.mp4, Actv.mp4, RAGE.png)
│       ├── MainMenu/           (MainMenuController.cs, MenuButtonAnimator.cs*)
│       └── Shared/             (UIManager.cs, UIScreen.cs, UIScreenRegistry.cs, UIPanel.cs,
│                                ConfirmationModal.cs, PauseMenuController.cs, GameOverScreenController.cs,
│                                Prefabs/ConfirmationModal.prefab, PauseMenu.prefab, GameOverScreen.prefab)
├── Pack_Heros/                 (Pacote 3D temporário para prototipação/graybox)
└── TextMesh Pro/               (Recursos essenciais do TMP)
```

---

## 2.3 Retrato Atual das 3 Cenas e dos 9 Prefabs (Hierarchies & Inspectors)

### A. Infraestrutura Persistente — [_Core.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Resources/_Core.prefab)
- **`_Core`** (`Layer 0: Default`): `GameCore`, `FrameRateManager` (`60 FPS`, `VSync Off`), `SettingsManager` (`DefaultGameSettings`), `InputManager` (`InputSystem_Actions`), `GameStateManager`.
  - **`├── EventSystem`** (`Layer 0`): `EventSystem` + `InputSystemUIInputModule` (`m_ActionsAsset = InputSystem_Actions`, `m_DeselectOnBackgroundClick = 0`).
  - **`└── UIRoot`** (`Layer 5: UI`): `Canvas` (`Screen Space - Overlay`, `sortingOrder = 100`), `CanvasScaler` (`1920×1080`, `Match = 0.5`), `UIManager` (`screenRegistry = UIScreenRegistry`, `playerHudPrefab = PlayerHUD`, `deathScreenDelay = 1.6s`).
- **Comportamento atual no boot:** Se o jogo inicia em `GameState.Intro` (`00_Intro`), nenhum prefab de UI é instanciado durante a abertura dos vídeos. Assim que o estado muda para `MainMenu` ou `Gameplay`, o `UIManager` instancia e cacheia `PauseMenu` (`order 100`), `GameOverScreen` (`order 150`), `ConfirmationModal` (`order 200`) sob `UIRoot`, e `PlayerHUD` (`order 10`) como Root Canvas irmão sob `_Core`.

### B. Cena `00_Intro` — [00_Intro.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/00_Intro.unity) (Build Index `0`, Habilitada)
- **`Main Camera`**: `Solid Color` preto, `AudioListener`, `PostProcessing: 0`.
- **`Canvas`** (`Screen Space - Overlay`, `1920×1080`, `GraphicRaycaster`):
  - `VideoDisplay` (`RawImage`, inicia inativo, `RaycastTarget: 0`)
  - `LogoDisplay` (`Image`, inicia inativo, `RaycastTarget: 0`)
  - `FadeOverlay` (`Image` preta `alpha = 1`, ativo, `RaycastTarget: 0`)
- **`IntroManager`**: `VideoPlayer` (`APIOnly`, `Direct`, `SkipOnDrop: 1`, `WaitForFirstFrame: 1`, `UnscaledGameTime`) + `IntroManager` (`PsStudio.mp4` → `Actv.mp4` → `RAGE.png`, `requiredStableFrames: 8`, `maxStableDeltaTime: 0.033`, `warmupTimeout: 2s`, `nextSceneName: "01_MainMenu"`).
- **`_SceneContext`**: `initialGameState = Intro (0)`.

### C. Cena `01_MainMenu` — [01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity) (Build Index `1`, Habilitada)
- **`Main Camera`**: `Solid Color` `#0E1117`, `AudioListener`, `PostProcessing: 0`.
- **`Canvas`** (`Screen Space - Overlay`, `1920×1080`, `GraphicRaycaster`):
  - `Background` (`Image` `#0E1117`, `RaycastTarget: 0`)
  - `TitleText` (`TextMeshProUGUI` `"Game Development"`, `RaycastTarget: 0`)
  - `MenuContainer` (`VerticalLayoutGroup`, sub-`Canvas`, `GraphicRaycaster`, `CanvasGroup`, `UIPanel` com `defaultSelectedObject = Btn_Play`) → `Btn_Play`, `Btn_Options`, `Btn_Credits`, `Btn_Quit` (cada botão com `MenuButtonAnimator` + `GlowOverlay`, `AccentBar`, `Label`).
  - `OptionsPanel` e `CreditsPanel` (sub-`Canvas` + `GraphicRaycaster` desabilitados, `UIPanel` pronto para expansão).
  - `FadeOverlay` (`Image` preta, `RaycastTarget: 0`).
  - `ConfirmationModal` *(instância local de Prefab — duplicada em relação ao `_Core`, ver Bloco 3 — Alto #1)*.
- **`MainMenuController`**: `playSceneName = "PrototipoMove"`, durações de fade configuráveis.
- **`_SceneContext`**: `initialGameState = MainMenu (1)`.

### D. Cena `PrototipoMove` — [PrototipoMove.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/PrototipoMove.unity) (Build Index `2`, Habilitada)
- **`Lighting`**: `Directional Light` + `Global Volume` (`SampleSceneProfile`).
- **`_SceneContext`**: `initialGameState = Gameplay (2)`.
- **`Environment`**:
  - `Floor` (`Layer 6: Environment`, `MeshCollider` `50m × 50m`).
  - `Level_Circuit`: `Start_Zone/Start_Pad`, `Barrier_Prefab` (×4), `Wall_Prefab` (×3 formando corredor com teto), `Test_Stairs_Step025` (`Step_01` a `Step_06` + `Stairs_Ramp_Collider` invisível a `30.96°` na `Layer 6`), `Test_Ramp_25deg` (`Ramp_Surface` + `Ramp_Platform` a `y ≈ 2.98m` na `Layer 6`).
- **`Main Camera`**: `Camera` (`Near: 0.1`, `Far: 250`, `PostProcessing: 1`, `SMAA`), `AudioListener`, `ThirdPersonCamera` (`target = Player`, `collisionLayers = Environment (64)`, `cameraRadius = 0.25`, `collisionBuffer = 0.08`).
- **`Player`** (`Tag: Player`, `Layer 0: Default`, pivô nos pés `y = 0`): `CharacterController` (`r = 0.35`, `h = 2`, `center = 0,1,0`, `skin = 0.04`), `PlayerMovement`, `PlayerAnimator`, `PlayerVitals` (`DefaultPlayerVitals.asset`) + filho `Hero_Ice` (`localPos.y = -0.04`, `Player_AC.controller`, `ApplyRootMotion = 0`).
- **`Enemies`**: instâncias de `Enemy_Fire.prefab` (saída do corredor, `15` dano) e `Enemy_Rock.prefab` (plataforma superior, `25` dano), ambos com `CharacterController` + `TestEnemyController` + `EnemyConfig` (`obstacleLayers = Environment (64)`).
- **`Interactables`**: `DemoGoalTrigger` (`BoxCollider` trigger + `DemoEndTrigger` + portal visual).
- **`--- GAMEPLAY ---`**: objeto vazio solto na raiz *(ver Bloco 3 — Baixo #11)*.

---

## 2.4 Decisões de Código C#, Bibliotecas e APIs Já Consolidadas (O Que Preservar)

Após leitura integral dos **31 scripts C#**, estas escolhas técnicas já atendem padrão profissional Indie/AAA e **devem ser preservadas**:

1. **Zero GC por Frame nos Loops Críticos (`Update` / `LateUpdate`):**
   - Nenhum script autoral faz `new` de classes gerenciadas, concatenação de `string`, LINQ ou `GetComponent` repetido por frame.
   - [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/Scripts/ThirdPersonCamera.cs#L60) usa `Physics.OverlapSphereNonAlloc` com buffer pré-alocado `Collider[8]`.
   - [StatBarView.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/HUD/StatBarView.cs#L47) usa `TMP_Text.SetText("{0} / {1}", safeCurrent, safeMax)` (sobrecarga numérica sem alocação de `string`) e redimensiona barras via `anchorMax.x` sem `LayoutGroup`.
2. **Matemática Independente de Framerate e Segura para Pause:**
   - Uso consistente de `1f - Mathf.Exp(-speed * dt)` em [PlayerMovement.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/Scripts/PlayerMovement.cs#L110), [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/Scripts/ThirdPersonCamera.cs#L179), [PlayerAnimator.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/Scripts/PlayerAnimator.cs#L70), [TestEnemyController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Enemies/Scripts/TestEnemyController.cs#L254), [MenuButtonAnimator.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/MainMenu/MenuButtonAnimator.cs#L119) e [StatBarView.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/HUD/StatBarView.cs#L72).
   - Transições de UI e timers fora de gameplay usam `Time.unscaledDeltaTime` e `WaitForSecondsRealtime`, funcionando perfeitamente com `Time.timeScale = 0f`.
3. **Otimização uGUI de Nível Estúdio:**
   - [UIPanel.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/UIPanel.cs#L80-L104) oculta telas desligando `_canvas.enabled = false` e `_raycaster.enabled = false` em vez de `GameObject.SetActive(false)`, evitando picos de CPU/GC ao abrir o `PauseMenu`.
   - [MenuButtonAnimator.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/MainMenu/MenuButtonAnimator.cs#L89-L90) corta a execução em repouso (`if (!_isAnimating) return;`), não sujando o vértice do Canvas quando parado.
   - [PlayerHUD.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/HUD/Prefabs/PlayerHUD.prefab) opera em Root Canvas próprio sem `GraphicRaycaster` e com `0` elementos `RaycastTarget`.
4. **Geometria de Combate 3D Reutilizável e Desacoplada de Rig:**
   - [CombatValidationUtility.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/CombatValidationUtility.cs) e [IDamageable.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/IDamageable.cs) em `PrototipoMove.Core` validam alcance horizontal, altura máxima (`|dy|`), cone frontal e obstrução dupla (`Linecast` + `SphereCast` com `QueryTriggerInteraction.Ignore`), prontos para qualquer inimigo, chefe ou ataque futuro do Player.
5. **APIs Modernas do Unity 6:**
   - Uso de `FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None)` em [UIManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/UIManager.cs#L438) (substituindo a API obsoleta `FindObjectsOfType`), `Animator.StringToHash` estático em todos os controladores de animação e `Application.Quit(0)` / `CanQuitApplication` respeitando regras de certificação de consoles (`#if UNITY_STANDALONE || UNITY_EDITOR`).

---

# BLOCO 3 — O QUE DEVEMOS CORRIGIR E MELHORAR (LACUNAS PARA O "MODELO OURO")

Não há **nenhum erro Crítico** no projeto hoje. Abaixo estão todos os **11 pontos técnicos** (2 Altos, 5 Médios e 4 Baixos) que separam o estado atual de uma fundação **Modelo Ouro** irrepreensível.

---

## 3.1 Prioridade ALTA (Bugs Latentes e Desconexões Funcionais)

### [ALTO #1] Instância Duplicada de `ConfirmationModal` em `01_MainMenu.unity` Fora da `UIStack`
- **Localização:** [01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity) (`PrefabInstance` `ConfirmationModal` sob `Canvas`) e [MainMenuController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/MainMenu/MainMenuController.cs#L17) / [MainMenuController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/MainMenu/MainMenuController.cs#L184-L204).
- **Evidência:** `MainMenuController` serializa e chama `confirmationModal.Show(...)` em uma instância local da cena (`IsManagedByStack = false`), enquanto o `UIManager` (no `_Core`) já instancia e mantém o `ConfirmationModal` global na `UIStack` (`sortingOrder = 200`).
- **Descrição técnica e Impacto:**
  1. Duas instâncias idênticas de `ConfirmationModal` ficam alocadas simultaneamente durante o Menu Principal.
  2. Quando o modal de Sair está aberto no Menu Principal, pressionar **`Gamepad Start`** (`UI/Pause` → `InputManager.OnUICancelPerformed` → `UIManager.HandleCancelInput`) **não fecha o modal**, pois `_screenStack.Count == 0` no `UIManager`. Além disso, `ESC` (`UI/Cancel`) depende exclusivamente da propagação de `ICancelHandler` a partir do botão focado — se o foco se perder, o atalho falha. No `PauseMenu`, `GameOverScreen` e `DemoEndTrigger` (que usam `GameCore.Instance.UI.ShowConfirmation`), todos os atalhos funcionam de forma determinística pela pilha.
- **Gravidade:** **ALTO**.
- **Solução recomendada:** Remover a `PrefabInstance` `ConfirmationModal` de `01_MainMenu.unity`, remover o campo `[SerializeField] private ConfirmationModal confirmationModal` de `MainMenuController` e chamar `GameCore.Instance.UI.ShowConfirmation(...)` ao clicar em **SAIR** (restaurando a interatividade e foco do `mainMenuPanel` nos callbacks).
- **Justificativa:** Fonte única de verdade para modais em todo o jogo, menor uso de memória e comportamento idêntico de teclado/controle em todas as cenas.

---

### [ALTO #2] `ThirdPersonCamera` Ignora `cameraSensitivity` e `invertYAxis` do `SettingsManager`
- **Localização:** [SettingsData.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/SettingsData.cs#L19-L20) e [SettingsManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/SettingsManager.cs#L16-L18) vs. [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/Scripts/ThirdPersonCamera.cs#L16-L17) e `#L194-L202`.
- **Evidência:** `SettingsManager` carrega, sanitiza e persiste `cameraSensitivity` (`0.2` a `3.0`, padrão `1.0`) e `invertYAxis` (`false`) em `settings.json`, mas `ThirdPersonCamera.HandleMouseLook()` usa apenas seus ganhos locais (`mouseSensitivity = 0.15` e `gamepadSensitivity = 140`) e subtrai sempre `pitch -= lookDelta.y * sensitivity`.
- **Impacto:** Os dados de câmera já modelados no `_Core` não têm efeito real no gameplay; quando os controles visuais do `OptionsPanel` forem ligados ao `SettingsManager`, a câmera ignorará as escolhas do jogador.
- **Gravidade:** **ALTO**.
- **Solução recomendada:** Em `ThirdPersonCamera`, obter `SettingsManager` via `GameCore.Instance.Settings`, multiplicar a sensibilidade base de mouse/gamepad por `CurrentSettings.cameraSensitivity` (fallback `1f`) e inverter o sinal vertical do `pitch` quando `CurrentSettings.invertYAxis` for `true`.
- **Justificativa:** Fecha a integração ponta a ponta entre persistência de opções e câmera 3D preservando a diferença de escala física entre delta de pixel (mouse) e graus/segundo (analógico de controle).

---

## 3.2 Prioridade MÉDIA (Arquitetura Modular, Unity 6 Internals e Dados)

### [MÉDIO #3] Acoplamentos Cruzados entre Módulos e Ausência de Assembly Definitions (`.asmdef`)
- **Localização:** Raiz de scripts compilada inteiramente em `Assembly-CSharp.csproj` (zero arquivos `.asmdef` em `Assets/_Project/`), com 4 dependências invertidas comprovadas:
  1. **`Core → UI`:** [GameCore.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/GameCore.cs#L2) importa `PrototipoMove.UI` para referenciar `UIManager`.
  2. **Lógica de interação de nível dentro do `Core`:** [DemoEndTrigger.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/DemoEndTrigger.cs#L5) reside em `Core/Scripts/` (`PrototipoMove.Core`), enquanto a pasta `Assets/_Project/Interactables/` está vazia.
  3. **`UI/Shared → UI/MainMenu`:** `PauseMenu.prefab`, `ConfirmationModal.prefab` e `GameOverScreen.prefab` dependem de [MenuButtonAnimator.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/MainMenu/MenuButtonAnimator.cs#L6), localizado na pasta e namespace de `MainMenu`.
  4. **`Camera → Player` e `Enemies → Player`:** [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/Scripts/ThirdPersonCamera.cs#L2) acopla na classe concreta `PlayerMovement` apenas para ler `IsSprinting`; [TestEnemyController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Enemies/Scripts/TestEnemyController.cs#L2) acopla diretamente em `PlayerVitals.Active`.
- **Impacto:** Sem `.asmdef`, o compilador permite acoplamentos circulares silenciosos e recompila todos os scripts do projeto a cada edição. Além disso, inimigos e câmera ficam presos às classes concretas atuais do Player.
- **Gravidade:** **MÉDIO**.
- **Solução recomendada:**
  1. Promover `MenuButtonAnimator` para `UI/Shared` (`PrototipoMove.UI`, preservando o GUID do `.meta` para não quebrar nenhum prefab!).
  2. Mover `DemoEndTrigger` para `Assets/_Project/Interactables/Scripts/`.
  3. Definir micro-contratos no `Core` (ex.: `ICameraFollowTarget` expondo `IsSprinting`/`Velocity`, registro de alvo principal `ICombatTarget : IDamageable`, e interface/registro `IUIService` ou inversão de inicialização do `UIManager`) para que `Core` nunca dependa de `UI` e `Camera`/`Enemies` sejam agnósticos ao `Player`.
  4. Criar `.asmdef` limpos por domínio (`PrototipoMove.Core`, `PrototipoMove.Player`, `PrototipoMove.Camera`, `PrototipoMove.Enemies`, `PrototipoMove.UI`).
- **Justificativa:** Garante arquitetura acíclica imposta pelo compilador e acelera o ciclo de compilação conforme o jogo escalar.

---

### [MÉDIO #4] Conflito Potencial do Unity 6 *Project-Wide Actions* (`InputSystem.actions`) com `InputManager` e `InputSystemUIInputModule`
- **Localização:** [EditorBuildSettings.asset](file:///c:/Users/User/Documents/Unity/PrototipoMove/ProjectSettings/EditorBuildSettings.asset#L18) (`com.unity.input.settings.actions`), [_Core.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Resources/_Core.prefab#L67) e [InputManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/InputManager.cs#L13).
- **Evidência e Fundamentação (Documentação Oficial Unity 6 Input System 1.20):**
  - No Unity 6, todo `InputActionAsset` atribuído em *Project Settings > Input System Package > Project-wide Actions* (`InputSystem.actions`) tem **todos os seus Action Maps habilitados automaticamente pelo motor** na entrada em Play Mode.
  - Hoje o mesmo asset (`GUID 052faaac...`) é compartilhado simultaneamente por `InputSystem.actions`, `InputManager` e `InputSystemUIInputModule`. Embora `GameStateManager` + `SceneContext` forcem `Disable()` no mapa inativo logo após o boot, qualquer reativação do `InputSystemUIInputModule` ou acesso externo a `InputSystem.actions` pode reabilitar ações do mapa `UI` por fora do `InputManager`.
  - Adicionalmente, [InputSystem_Actions.inputactions](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Input/InputSystem_Actions.inputactions) ainda carrega ações e Control Schemes de template não usados pelo jogo (`Previous`, `Next`, `XR`, `Touch`, `Joystick`).
- **Gravidade:** **MÉDIO**.
- **Solução recomendada:** Desvincular o asset do slot global *Project-wide Actions* (mantendo o `InputManager` como único dono explícito de `Enable()`/`Disable()` dos mapas e sincronizando `InputSystemUIInputModule.enabled` com estados de UI) e limpar esquemas/ações de template desnecessários quando fechar o mapa de controles do jogo.
- **Justificativa:** Elimina estado global implícito do pacote Input System competindo com a máquina de estados explícita do projeto (`GameStateManager`).

---

### [MÉDIO #5] Simetria Incompleta de Reset Estático para *Fast Enter Play Mode* (*Domain Reload* Desativado)
- **Localização:** [EditorSettings.asset](file:///c:/Users/User/Documents/Unity/PrototipoMove/ProjectSettings/EditorSettings.asset#L27-L28), [FrameRateManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/FrameRateManager.cs#L7), [GameCore.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/GameCore.cs#L13) e [SettingsManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/SettingsManager.cs#L10).
- **Evidência:** [PlayerVitals.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/Scripts/PlayerVitals.cs#L19-L24) já aplica o padrão-ouro do Unity 6 (`[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]`) para limpar campos e eventos estáticos antes de `BeforeSceneLoad`. Porém:
  - `FrameRateManager.Instance` não possui nem `OnDestroy()` nem `SubsystemRegistration` (mantém referência estática para instância destruída após sair do Play Mode).
  - `GameCore.Instance` e `SettingsManager.Instance` limpam apenas em `OnDestroy()`, sem barreira em `SubsystemRegistration`.
- **Impacto:** Se a equipe ativar *Disable Domain Reload* no Unity 6 para entrar em Play Mode instantaneamente (<0.3s), referências estáticas residuais após uma parada abrupta no Editor podem reter memória ou causar estado sujo entre sessões.
- **Gravidade:** **MÉDIO**.
- **Solução recomendada:** Adicionar `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` em `GameCore`, `SettingsManager` e `FrameRateManager` (além de `OnDestroy` em `FrameRateManager`), e preferir acesso centralizado via `GameCore.Instance.Settings` / `GameCore.Instance.FrameRate`.
- **Justificativa:** Conformidade 100% com as diretrizes oficiais da Unity para *Configurable Enter Play Mode*.

---

### [MÉDIO #6] Configurações de `PlayerMovement` e `ThirdPersonCamera` Presas na Cena e Ausência de Prefabs de Gameplay
- **Localização:** [PlayerMovement.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/Scripts/PlayerMovement.cs#L13-L25), [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/Scripts/ThirdPersonCamera.cs#L11-L47) e pastas vazias `Assets/_Project/Player/Prefabs/` e `Assets/_Project/Camera/Configs/`.
- **Evidência:** Enquanto `PlayerVitals` e `TestEnemyController` já são *data-driven* via `ScriptableObject`, os 10 parâmetros de locomoção/pulo do Player e os 22 parâmetros da câmera continuam serializados diretamente na cena `PrototipoMove.unity`, e nem o `Player` nem a câmera de gameplay são Prefabs.
- **Impacto:** Assim que a primeira fase linear oficial for criada além da graybox, qualquer ajuste fino de velocidade, gravidade, Coyote Time ou offset de câmera precisará ser replicado cena por cena, gerando divergência de valores e conflitos de merge em arquivos `.unity`.
- **Gravidade:** **MÉDIO**.
- **Solução recomendada:** Criar `PlayerMovementConfig` (`Assets/_Project/Player/Configs/`) e `ThirdPersonCameraConfig` (`Assets/_Project/Camera/Configs/`), e extrair `Player.prefab` (`Assets/_Project/Player/Prefabs/`) e `GameplayCamera.prefab`.
- **Justificativa:** Completa a arquitetura de dados desacoplada em 100% das entidades jogáveis e permite balancear *game feel* editando apenas `.asset` leves sem tocar nas cenas.

---

### [MÉDIO #7] Duplicação de Carregamento de Cena em 5 Classes e Falta de Transição/Fade Unificado
- **Localização:** [IntroManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Intro/IntroManager.cs#L310-L320) (`LoadScene` síncrono), [MainMenuController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/MainMenu/MainMenuController.cs#L124-L167), [PauseMenuController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/PauseMenuController.cs#L154-L168), [GameOverScreenController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/GameOverScreenController.cs#L112-L146) e [DemoEndTrigger.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/DemoEndTrigger.cs#L106-L139).
- **Evidência:** Cinco classes reimplementam validação `Application.CanStreamedLevelBeLoaded`, mudança para `GameState.Loading` e `LoadSceneAsync` (ou `LoadScene`), sendo que retornar ao menu via Pause, GameOver ou Fim da Demo produz corte seco (*hard cut*), enquanto entrar pelo MainMenu possui fade-out.
- **Gravidade:** **MÉDIO**.
- **Solução recomendada:** Implementar um `SceneTransitionService` enxuto no `_Core` (conforme já previsto na Alternativa C de [backlog_decisoes_arquiteturais.md](file:///c:/Users/User/Documents/Unity/PrototipoMove/docs/backlog_decisoes_arquiteturais.md#L40-L59), usando apenas cortina de cor sólida sem texturas pesadas em `Resources`), centralizando fade-out → `LoadSceneAsync` → fade-in e trava anti-dupla-transição.
- **Justificativa:** Aplica DRY (elimina 5 rotinas repetidas) e padroniza o acabamento visual em todas as trocas de fase do jogo.

---

## 3.3 Prioridade BAIXA (Polimento de Física, UI, Persistência e Higiene de Projeto)

### [BAIXO #8] Física 3D: Layers Dedicadas, `LayerCollisionMatrix`, `Floor` e Colisores nos Ossos de `Pack_Heros`
- **Localização:** [DynamicsManager.asset](file:///c:/Users/User/Documents/Unity/PrototipoMove/ProjectSettings/DynamicsManager.asset#L20), [TagManager.asset](file:///c:/Users/User/Documents/Unity/PrototipoMove/ProjectSettings/TagManager.asset#L7-L16) e [PrototipoMove.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/PrototipoMove.unity).
- **Evidência:**
  1. `m_LayerCollisionMatrix` tem todos os pares 32×32 habilitados (`ff...ff`), e `Player`, `Enemies` e `DemoGoalTrigger` dividem a `Layer 0 (Default)`.
  2. `Floor` usa `MeshCollider` plano sem espessura em vez de `BoxCollider`, e a geometria fixa do cenário está com `m_StaticEditorFlags: 0`.
  3. Os prefabs temporários de `Pack_Heros` (`Hero_Ice`, `Hero_Fire`, `Hero_Rock`) possuem `14` `CapsuleCollider` sem `Rigidbody` nos ossos animados na Layer `Default`.
- **Solução recomendada:** Criar layers `Player`, `Enemy` e `Trigger`/`Interactable`; desligar pares desnecessários na matriz de colisão do PhysX; trocar o `MeshCollider` do piso por `BoxCollider` e marcar geometria estática; e, ao substituir `Pack_Heros` pelos personagens definitivos (ou ao criar `Player.prefab`), manter ossos sem colisores estáticos soltos.

---

### [BAIXO #9] Higiene Fina de UI: Layer de `PauseMenu`, `RaycastTarget`, `GraphicRaycaster` e `MenuButton.prefab`
- **Localização:** [PauseMenu.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/Prefabs/PauseMenu.prefab), [ConfirmationModal.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/Prefabs/ConfirmationModal.prefab), [GameOverScreen.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/Prefabs/GameOverScreen.prefab), [00_Intro.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/00_Intro.unity#L350) e [01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity).
- **Evidência:**
  - Objeto raiz de `PauseMenu.prefab` está na `Layer 0 (Default)` em vez de `Layer 5 (UI)`.
  - `PauseCard`, `DialogCard` e `GameOverCard` estão com `m_RaycastTarget: 1` sem necessidade (o `Backdrop` já bloqueia cliques ao fundo).
  - `Canvas` de `00_Intro.unity` e `Canvas` raiz de `01_MainMenu.unity` possuem `GraphicRaycaster` ativo sem botões diretos neles.
  - Botões estilizados com `MenuButtonAnimator` são cópias locais em `01_MainMenu` e nos prefabs de UI em vez de um Nested Prefab `MenuButton.prefab` (e `MenuButtonAnimator` pode receber `ISubmitHandler` para pulso visual ao confirmar no teclado/controle).
- **Solução recomendada:** Ajustar `Layer 5 (UI)` em `PauseMenu`, desmarcar `RaycastTarget` nos 3 cards, remover os 2 `GraphicRaycaster` ociosos e, quando consolidar a identidade visual definitiva da UI, extrair `MenuButton.prefab` + `ISubmitHandler`.

---

### [BAIXO #10] Escrita Atômica no `settings.json`, Padronização de `CreateAssetMenu` e Futuro `AudioMixer`
- **Localização:** [SettingsManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/SettingsManager.cs#L119-L130) e [GameSettingsConfig.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/GameSettingsConfig.cs#L5).
- **Evidência:**
  - `SaveSettings()` grava direto no arquivo final com `File.WriteAllText(_saveFilePath, json)` (se houver queda de energia/crash durante a escrita, o arquivo pode truncar — embora `LoadSettings` já tenha `try/catch` seguro).
  - `GameSettingsConfig` usa `menuName = "Game/Config/Game Settings Config"`, enquanto os demais assets usam `"PrototipoMove/..."`.
  - `musicVolume` e `sfxVolume` já são persistidos em `SettingsData`, aguardando integração futura com um `AudioMixer` (`Master` / `Music` / `SFX`).
- **Solução recomendada:** Gravar primeiro em `settings.json.tmp` e substituir atomicamente `settings.json`; padronizar `menuName = "PrototipoMove/Core/Game Settings Config"`; e manter o `AudioMixer` mapeado para a etapa de sonorização.

---

### [BAIXO #11] Higiene de Hierarchy, Pacotes UPM, `ProjectSettings` e Sincronização de `docs/`
- **Localização:** [PrototipoMove.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/PrototipoMove.unity), [Packages/manifest.json](file:///c:/Users/User/Documents/Unity/PrototipoMove/Packages/manifest.json), [ProjectSettings.asset](file:///c:/Users/User/Documents/Unity/PrototipoMove/ProjectSettings/ProjectSettings.asset#L15) e [backlog_decisoes_arquiteturais.md](file:///c:/Users/User/Documents/Unity/PrototipoMove/docs/backlog_decisoes_arquiteturais.md).
- **Evidência:**
  - GameObject separador vazio `--- GAMEPLAY ---` ativo na raiz de `PrototipoMove.unity` (`Tag: Untagged`).
  - Pacotes UPM de template sem uso no projeto: `com.unity.visualscripting`, `com.unity.collab-proxy` (Unity VCS) e `com.unity.multiplayer.center`.
  - `companyName: DefaultCompany` em `ProjectSettings.asset` (define pasta de `Application.persistentDataPath`) e presets `Mobile_RPAsset`/`SampleSceneProfile` herdados do template inicial.
  - `docs/backlog_decisoes_arquiteturais.md` ainda lista `GameOver` e retorno ao menu pelo `PauseMenu` como itens futuros, embora já estejam implementados.
- **Solução recomendada:** Remover `--- GAMEPLAY ---` (mantendo `Player` e `Main Camera` direto na raiz para melhor paralelismo de `Transform` da Unity); remover os 3 pacotes UPM não utilizados pelo Package Manager/CLI; definir `companyName` oficial do estúdio; e atualizar o `backlog_decisoes_arquiteturais.md`.

---

# BLOCO 4 — ROTEIRO DE EXECUÇÃO PARA O SELO "MODELO OURO"

O roteiro completo foi estruturado em **3 pacotes curtos** (com validação e commit entre cada pacote). **Todos os 3 pacotes foram concluídos (`v10.1` → `v10.3`), alcançando o Selo "Modelo Ouro" de Pré-Produção:**

| Ordem | Pacote de Entrega | Status | Escopo Exato |
| :---: | :--- | :---: | :--- |
| **1º** | **Blindagem Funcional, Escala e Core** *(Alto Impacto / Rápido)* | **CONCLUÍDO (`v10.1`)** | • **[Alto #1] Resolvido:** removido `ConfirmationModal` duplicado de `01_MainMenu.unity` e unificado `MainMenuController` no `UIManager.ShowConfirmation`.<br>• **[Alto #2] Resolvido:** `ThirdPersonCamera` conectada ao `SettingsManager` (`cameraSensitivity` + `invertYAxis`).<br>• **[Alto — Áudio `v8`] Resolvido:** `UIAudioPlayer` conectado ao `SettingsManager.CurrentSettings.sfxVolume`.<br>• **[Médio #5] & [Baixo #10] Resolvidos:** `SubsystemRegistration` em `GameCore`, `SettingsManager` e `FrameRateManager` (+ `OnDestroy`) e escrita atômica em `settings.json`.<br>• **[Baixo #9 / #11 / VRAM / `v10.1`] Resolvidos:** escala `1.3447x` do cavalo consolidada no `ModelImporter` com raízes `(1,1,1)`, `PF_Hitching_Post` na `Layer 6`, 7 mapas `AO` em `SingleChannel` (`BC4`), `Start_Pad` `Static` + Instancing, remoção de `--- GAMEPLAY ---`, `PauseMenu` na `Layer 5 (UI)`, `RaycastTarget = false` nos cards e `backlog_decisoes_arquiteturais.md` sincronizado. |
| **2º** | **Modularização Real, `.asmdef`, Input e Transição Global** | **CONCLUÍDO (`v10.2`)** | • **[Médio #3] Resolvido:** `MenuButtonAnimator` promovido para `UI/Shared` (`PrototipoMove.UI`) e `DemoEndTrigger` movido para `Interactables/Scripts/` (`PrototipoMove.Interactables`) preservando GUIDs; `GameCore`, `ThirdPersonCamera`, `TestEnemyController`, `PlayerHUDController` e `UIManager` desacoplados via interfaces no `Core` (`IUIService`, `ICameraFollowTarget`, `IPlayerVitalsProvider` + `ActivePlayerRegistry`).<br>• **6 Assembly Definitions (`.asmdef`) acíclicos ativos:** `PrototipoMove.Core`, `PrototipoMove.Player`, `PrototipoMove.Camera`, `PrototipoMove.Enemies`, `PrototipoMove.Interactables` e `PrototipoMove.UI`.<br>• **[Médio #4] Resolvido:** `InputSystem_Actions` desvinculado de *Project-wide Actions* (`com.unity.input.settings.actions`).<br>• **[Médio #7] Resolvido:** `SceneTransitionService` global no `_Core.prefab` (fade-out → `LoadSceneAsync` → fade-in), eliminando cortes secos e rotinas duplicadas em `MainMenuController`, `PauseMenuController`, `GameOverScreenController` e `DemoEndTrigger`. |
| **3º** | **Data-Driven 100%, Física e Limpeza Final de Template** | **CONCLUÍDO (`v10.3`)** | • **[Médio #6] Resolvido:** criados `PlayerMovementConfig` (`DefaultPlayerMovementConfig.asset`) e `ThirdPersonCameraConfig` (`DefaultThirdPersonCameraConfig.asset`), e extraídos `Player.prefab` e `GameplayCamera.prefab` (conectados em `PrototipoMove.unity` com auto-resolução em novas cenas).<br>• **[Baixo #8] Resolvido:** configuradas Layers dedicadas (`7: Player`, `8: Enemy`, `9: Interactable`), enxugada `LayerCollisionMatrix` (`Environment↔Environment` off; `Interactable` apenas com `Player`) e removido `Environment/Floor` legado inativo (`MeshCollider`).<br>• **[Baixo #9 / #10 / #11 residuais] Resolvidos:** removidos os 2 `GraphicRaycaster` ociosos nos Canvas raiz de `00_Intro` / `01_MainMenu`, padronizado `menuName` de `GameSettingsConfig`, definido `companyName = "PrototipoMove"` em `ProjectSettings` e removidos os 3 pacotes UPM de template (`com.unity.visualscripting`, `com.unity.collab-proxy`, `com.unity.multiplayer.center`). |

---

# BLOCO 5 — ATUALIZAÇÃO PÓS-`v10` (`v7` → `v10.1`: ARTE 3D STYLIZED PBR, ÁUDIO UI, CAVALO E BLINDAGEM)

### Evoluções Entregues entre `v7` e `v10`
- **`v7` (`4010a52`):** Piso `Floor_Grass` otimizado + Muralhas e Barreiras em ruínas Stylized PBR (`Walls`, `Barriers`), `Static` + `GPU Resident Drawer`.
- **`v8` (`25fc084`):** Pacote de 5 SFX cristalinos de UI (`48kHz`, fade-out S-curve) + `UIAudioPlayer` e `UIAudioConfig` persistentes em `_Core/UIRoot`.
- **`v9` (`9858992`):** Reta final medieval completa em Stylized PBR (`PF_Medieval_Stairs`, `PF_Medieval_Bridge`, `PF_Castle_Bastion`, `PF_Castle_Gate_Arch`) substituindo o circuito graybox final.
- **`v10` (`161ee33`):** Estação de amarração modular (`PF_Hitching_Post`, `PF_Tether_Rope` com rig de 9 ossos + `TetherRopeController` zero-GC e `PF_Horse_Arabian` 1K com URP `MetallicSmoothness` RGBA, `M_Horse_Hair` Opaque+AlphaClip, `4 Bones`, `CullUpdateTransforms` e `Horse_Idle`).

### Consolidação Aplicada na `v10.1` (Etapas A e B)
- **Resolvidos:**
  - Escala `1.3447x` do cavalo consolidada no `ModelImporter` de `SM_Horse_Arabian.fbx` mantendo `Transform` raiz `(1, 1, 1)` (pronto para futura montaria), `CapsuleCollider` horizontal ajustado (`r = 0.56, h = 2.89`), cascos em `Y = 0.000`, `PF_Tether_Rope` em `(1, 1, 1)` alinhado com curva REST sob medida e `localBounds` seguro, e `PF_Hitching_Post` promovido para `Layer 6 (Environment)`.
  - **[ALTO #1] Resolvido:** Removida instância duplicada de `ConfirmationModal` em `01_MainMenu.unity`; `MainMenuController` unificado na `UIStack` global (`GameCore.Instance.UI.ShowConfirmation`).
  - **[ALTO #2] Resolvido:** `ThirdPersonCamera` conectada ao `SettingsManager` (`cameraSensitivity` + `invertYAxis`).
  - **[ALTO — Áudio `v8`] Resolvido:** `UIAudioPlayer` conectado ao `SettingsManager.CurrentSettings.sfxVolume`.
  - **[MÉDIO #5] & [BAIXO #10] Resolvidos:** Adicionado `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]` em `GameCore`, `SettingsManager` e `FrameRateManager` (além de `OnDestroy` em `FrameRateManager`) e escrita atômica via arquivo temporário em `SettingsManager.SaveSettings()`.
  - **[BAIXO #9 / #11 / VRAM] Resolvidos:** Compressão single-channel `R8/BC4` nos mapas `AO`, `Start_Pad` marcado `Static` + `enableInstancing` em `M_Demo_Accent`, remoção do separador vazio `--- GAMEPLAY ---`, `PauseMenu` na `Layer 5 (UI)` e `RaycastTarget = false` nos cards de `PauseMenu`/`ConfirmationModal`/`GameOverScreen`.
- **Próximos passos reservados para antes das fases definitivas (Pacotes 2 e 3):**
  - Extração de `Player.prefab`, `GameplayCamera.prefab`, `PlayerMovementConfig` e `ThirdPersonCameraConfig` (**Médio #6**).
  - Desacoplamento via interfaces + Assembly Definitions (`.asmdef`) (**Médio #3**) e `SceneTransitionService` global (**Médio #7**).
  - Refino de `LayerCollisionMatrix` + remoção de pacotes UPM de template (**Baixo #8 / #11**) e desvinculação do *Project-wide Actions* (**Médio #4**).
