# Auditoria Arquitetural e Técnica Completa — `PrototipoMove` (Unity 6.3 URP)

**Engine / Pipeline:** Unity `6000.3.30f1` — Universal Render Pipeline (`17.3.0`) + Input System (`1.20.1`)  
**Escopo Auditado:** 100% dos arquivos em `Assets/_Project`, `Assets/Settings`, `Assets/Pack_Heros`, `ProjectSettings`, `Packages/manifest.json` e estado ao vivo do Editor via Unity Pipeline (`porta 7800`).  
**Integridade da Auditoria:** Somente leitura (`git status --short` limpo; zero arquivos, cenas, prefabs ou configurações alterados).

> [!NOTE]
> **Transparência Metodológica (Regra 10):** A cena [PrototipoMove.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/PrototipoMove.unity) foi auditada **simultaneamente ao vivo no Unity Editor** (`unity command scene get_hierarchy` e `console status`, com `0` erros e `0` warnings) **e via leitura integral das 1.364 linhas de YAML serializado**. Para respeitar rigorosamente a trava de não alterar nem mesmo o estado aberto da sua sessão no Editor, as cenas [00_Intro.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/00_Intro.unity) (776 linhas) e [01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity) (2.875 linhas) não foram abertas à força no Editor, mas lidas **100% linha a linha em `Force Text` YAML** com resolução cruzada de todos os `fileID` e `guid` contra `.meta`, Prefabs e código-fonte dos pacotes em `Library/PackageCache`.

---

## A. Diagnóstico Geral

### Como o projeto está estruturado hoje
O `PrototipoMove` encontra-se no estágio de **Fundação Arquitetural + Protótipo Vertical Inicial (v5)**, composto por **13 scripts C# autorais**, **3 cenas principais** (`00_Intro`, `01_MainMenu`, `PrototipoMove`), **3 prefabs autorais** (`_Core`, `Barrier_Prefab`, `Wall_Prefab`), **1 `ScriptableObject` de configuração** (`DefaultGameSettings`) e **1 pacote de terceiros** (`Assets/Pack_Heros`).

```mermaid
flowchart TD
    Boot["CoreBootstrapper (BeforeSceneLoad)"] -->|"Resources.Load('_Core')"| Core["_Core (DontDestroyOnLoad)"]
    Core --> GC["GameCore"]
    GC -->|"1º Initialize()"| FRM["FrameRateManager"]
    GC -->|"2º Initialize(FrameRate)"| SM["SettingsManager"]
    SM -->|"Fábrica"| CFG["DefaultGameSettings.asset"]
    SM <-->|"JSON I/O"| JSON["persistentDataPath/settings.json"]

    S0["00_Intro.unity (IntroManager)"] -->|"LoadScene('01_MainMenu')"| S1["01_MainMenu.unity (MainMenuController)"]
    S0 -.->|"Lê masterVolume"| SM
    S1 -.->|"Stub Debug.Log (Desconectado)"| S2["PrototipoMove.unity (disabled no Build!)"]

    subgraph Gameplay ["PrototipoMove.unity"]
        PM["PlayerMovement"] -->|"Move()"| CC["CharacterController"]
        PA["PlayerAnimator"] -->|"Lê velocity / IsSprinting"| PM
        PA -->|"Hashes"| AC["Player_AC.controller"]
        TPC["ThirdPersonCamera"] -->|"Lê Transform, CC e IsSprinting"| PM
    end

    SM -. "FALTA CONEXÃO (cameraSensitivity / invertYAxis)" .-x TPC
    IA["InputSystem_Actions.inputactions"] -. "IGNORADO (Polling direto Keyboard/Mouse)" .-x PM
    IA -. "IGNORADO" .-x TPC
```

### Nível de Maturidade Arquitetural Identificado
**Classificação:** **Intermediário-Alto em intenção e disciplina de código / Inicial-Intermediário em integração sistêmica e higiene de produção 3D.**

O código C# autoral demonstra **cuidados raros em protótipos iniciais** — amortecimento exponencial independente de FPS (`1f - Mathf.Exp(-speed * dt)`), hashes estáticos no `Animator`, uso consistente de `Time.unscaledDeltaTime` em UI, corte de `Update` ocioso em `MenuButtonAnimator` para não sujar o Canvas, proteção contra teto no `CharacterController` e máquina de estados defensiva com timeouts/failsafes no `IntroManager`.

Por outro lado, a auditoria profunda revelou **desconexões estruturais importantes entre sistemas que já foram criados para conversar entre si** (ex.: `SettingsManager` modela sensibilidade e inversão Y, mas `ThirdPersonCamera` os ignora; `InputSystem_Actions.inputactions` está registrado no projeto, mas todos os scripts fazem polling hardcoded de teclado/mouse; `UIPanel` está anexado aos painéis do menu, mas `MainMenuController` o contorna), além de **problemas concretos de física/renderização/build** (`PrototipoMove.unity` desmarcada no Build Settings, 13 `CapsuleCollider` estáticos animados por frame nos ossos de `Hero_Ice`, `far clip plane = 25m` menor que o piso de `50m`, e perda total de foco de teclado/controle no menu ao clicar no fundo).

---

## B. Análise Individual das Três Cenas (Hierarchies & Inspectors)

### 1. Cena `00_Intro` — [00_Intro.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/00_Intro.unity)
* **Build Settings:** Habilitada (`enabled: 1`, índice `0`).
* **Finalidade:** Exibir sequência de abertura (2 vídeos MP4 + 1 imagem estática) com transições de fade e carregar `01_MainMenu`.

#### Hierarchy Completa e Componentes
| Caminho na Hierarchy | Ativo | Layer / Tag | Componentes | Papel Arquitetural |
| :--- | :---: | :---: | :--- | :--- |
| `Main Camera` | Sim | `Default` / `MainCamera` | `Transform`, `Camera`, `AudioListener`, `UniversalAdditionalCameraData` | Câmera de fundo sólido preto (`ClearFlags: Solid Color`, RGB `0,0,0`). |
| `Canvas` | Sim | `UI` / `Untagged` | `RectTransform`, `Canvas` (`Screen Space - Overlay`), `CanvasScaler` (`Scale With Screen Size`, `1920×1080`, `Match: 0.5`), `GraphicRaycaster` | Raiz visual da introdução. |
| `├── VideoDisplay` | **Não** | `UI` / `Untagged` | `RectTransform` (stretch full), `CanvasRenderer`, `RawImage` (`RaycastTarget: 0`) | Recebe `VideoPlayer.texture` sob demanda. |
| `├── LogoDisplay` | **Não** | `UI` / `Untagged` | `RectTransform` (centro, `800×450`), `CanvasRenderer`, `Image` (`RaycastTarget: 0`, `PreserveAspect: 0` no YAML) | Exibe sprites estáticos da sequência. |
| `└── FadeOverlay` | Sim | `UI` / `Untagged` | `RectTransform` (stretch full), `CanvasRenderer`, `Image` (preto `a=1`, `RaycastTarget: 0`) | Cortina preta de fade-in/fade-out (último filho = renderiza por cima). |
| `EventSystem` | Sim | `Default` / `Untagged` | `Transform`, `EventSystem`, `InputSystemUIInputModule` | Infraestrutura de eventos de UI (ociosa nesta cena, pois não há interação). |
| `IntroManager` | Sim | `Default` / `Untagged` | `Transform`, `VideoPlayer`, `IntroManager` | Orquestrador da sequência e transição de cena. |

#### Inspeção Minuciosa dos Inspectors (`00_Intro`)
* **`IntroManager`:**
  * Todas as referências (`videoDisplay`, `logoDisplay`, `fadeOverlay`) estão corretamente atribuídas; zero referências quebradas.
  * `introSequence` (3 itens):
    1. `Video`: `PsStudio.mp4` (`18,97 MB`, transcode H.264 `1920×1080` ativo no `.meta`).
    2. `Video`: `Actv.mp4` (`2,68 MB`, transcode H.264 `1920×1080` ativo no `.meta`).
    3. `Image`: `RAGE_0` ([RAGE.png](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Intro/Media/RAGE.png), `600×600`), `imageDuration: 2.5s`.
  * Valores serializados vs. padrão do script: `delayBetweenItems` está em **`0.5s`** na cena (no script o default é `0.3f`); `fadeInDuration: 0.8`, `fadeOutDuration: 0.8`, `requiredStableFrames: 5`, `maxStableDeltaTime: 0.05`, `warmupTimeout: 1.5`, `videoPrepareTimeout: 5`, `nextSceneName: "01_MainMenu"`.
  * `m_EditorClassIdentifier` serializado como `Assembly-CSharp::IntroManager` (resquício anterior à adição do namespace `PrototipoMove.UI.Intro`, inofensivo pois a Unity resolve pelo GUID do script, mas indica que a cena não foi re-serializada após o namespace).
* **`VideoPlayer`:** `RenderMode: APIOnly (4)`, `AudioOutputMode: Direct (2)`, `PlayOnAwake: 0`, `SkipOnDrop: 1`, `WaitForFirstFrame: 1`, `Looping: 0`, `TimeUpdateMode: UnscaledGameTime (2)`. Coerente e alinhado às regras do projeto.
* **Observações de Inspector em `00_Intro`:**
  * `Main Camera` renderiza todas as 32 layers (`m_CullingMask: Everything`), com `m_RenderShadows: 1`, `m_HDR: 1` e `m_AllowMSAA: 1` em uma cena 100% `Screen Space - Overlay` sem objetos 3D.
  * `Canvas` possui `GraphicRaycaster` ativo e um `EventSystem` na cena, embora `00_Intro` não tenha nenhum elemento clicável nem sistema de "Pular Intro".
  * `LogoDisplay` está com `m_PreserveAspect: 0` no Inspector, sendo sobrescrito para `true` via código no `Awake()` de `IntroManager`.

---

### 2. Cena `01_MainMenu` — [01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity)
* **Build Settings:** Habilitada (`enabled: 1`, índice `1`).
* **Finalidade:** Menu principal com navegação híbrida Teclado/Controle/Mouse e estrutura preparada para subpainéis (`OptionsPanel`, `CreditsPanel`).

#### Hierarchy Completa e Componentes
| Caminho na Hierarchy | Ativo | Layer / Tag | Componentes | Papel Arquitetural |
| :--- | :---: | :---: | :--- | :--- |
| `Main Camera` | Sim | `Default` / `MainCamera` | `Transform`, `Camera` (`Solid Color` `#0E1117`), `AudioListener`, `UniversalAdditionalCameraData` | Fundo escuro da cena de menu. |
| `Canvas` | Sim | `UI` / `Untagged` | `RectTransform`, `Canvas` (`Screen Space - Overlay`), `CanvasScaler` (`1920×1080`, `Match: 0.5`), `GraphicRaycaster` | Canvas raiz do menu. |
| `├── Background` | Sim | `UI` / `Untagged` | `RectTransform` (stretch full), `CanvasRenderer`, `Image` (`#0E1117`, `RaycastTarget: 0`) | Fundo sólido em UI (mesma cor da câmera). |
| `├── TitleText` | Sim | `UI` / `Untagged` | `RectTransform` (top-left `160, -140`, `800×120`), `CanvasRenderer`, `TextMeshProUGUI` (`"Game Development"`, size `72`) | Título provisório do jogo. |
| `├── MenuContainer` | Sim | `UI` / `Untagged` | `RectTransform` (`420×360`), `VerticalLayoutGroup` (`Spacing: 18`), `CanvasGroup`, `Canvas` (sub-canvas), `GraphicRaycaster`, `UIPanel` | Painel de botões principais. |
| `│   ├── Btn_Play` | Sim | `UI` / `Untagged` | `RectTransform` (`h=64`), `CanvasRenderer`, `Image`, `Button` (`Transition: None`), `MenuButtonAnimator` | Botão Jogar (`GlowOverlay`, `AccentBar`, `Label`). |
| `│   ├── Btn_Options` | Sim | `UI` / `Untagged` | `RectTransform` (`h=64`), `CanvasRenderer`, `Image`, `Button` (`Transition: None`), `MenuButtonAnimator` | Botão Opções (`GlowOverlay`, `AccentBar`, `Label`). |
| `│   ├── Btn_Credits` | Sim | `UI` / `Untagged` | `RectTransform` (`h=64`), `CanvasRenderer`, `Image`, `Button` (`Transition: None`), `MenuButtonAnimator` | Botão Créditos (`GlowOverlay`, `AccentBar`, `Label`). |
| `│   └── Btn_Quit` | Sim | `UI` / `Untagged` | `RectTransform` (`h=64`), `CanvasRenderer`, `Image`, `Button` (`Transition: None`), `MenuButtonAnimator` | Botão Sair (`GlowOverlay`, `AccentBar`, `Label`). |
| `├── OptionsPanel` | Sim | `UI` / `Untagged` | `RectTransform` (stretch full), `Canvas` (`enabled: 0`), `GraphicRaycaster` (`enabled: 0`), `CanvasGroup` (`alpha: 0`), `UIPanel` | Subpainel vazio reservado para Opções. |
| `├── CreditsPanel` | Sim | `UI` / `Untagged` | `RectTransform` (stretch full), `Canvas` (`enabled: 0`), `GraphicRaycaster` (`enabled: 0`), `CanvasGroup` (`alpha: 0`), `UIPanel` | Subpainel vazio reservado para Créditos. |
| `└── FadeOverlay` | Sim | `UI` / `Untagged` | `RectTransform` (stretch full), `CanvasRenderer`, `Image` (preto `a=1`, `RaycastTarget: 0`) | Cortina de fade-in inicial (desativada ao fim do fade). |
| `EventSystem` | Sim | `Default` / `Untagged` | `Transform`, `EventSystem`, `InputSystemUIInputModule` | Processamento de navegação e ponteiro. |
| `MainMenuController` | Sim | `Default` / `Untagged` | `Transform`, `MainMenuController` | Controlador de entrada na cena e cliques dos botões. |

#### Inspeção Minuciosa dos Inspectors (`01_MainMenu`)
1. **Quebras de linha ocultas nos textos dos botões (`TextMeshProUGUI.m_text`):**
   * `Btn_Play/Label` ([01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity#L179-L181)): serializado como `'JOGAR\n\n'` (**duas quebras de linha no final**).
   * `Btn_Credits/Label` ([01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity#L2257)): serializado como `"CRÉDITOS\n"` (**uma quebra de linha no final**).
   * `Btn_Options/Label` (`"OPÇÕES"`) e `Btn_Quit/Label` (`"SAIR"`): sem quebras de linha.
   * Como os 4 textos usam `m_VerticalAlignment: 512` (Middle), as linhas vazias extras deslocam `JOGAR` e `CRÉDITOS` verticalmente para cima dentro do botão de `64px`.
2. **`EventSystem` + `InputSystemUIInputModule`:**
   * `EventSystem.m_FirstSelected: {fileID: 0}` ([01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity#L1847)).
   * `InputSystemUIInputModule.m_DeselectOnBackgroundClick: 1` ([01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity#L1831)).
   * `m_ActionsAsset` aponta para `DefaultInputActions` interno do pacote Input System (`guid: ca9f5fa9...`), ignorando [InputSystem_Actions.inputactions](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/InputSystem_Actions.inputactions) do projeto.
3. **Botões duplicados manualmente na cena (ausência de Prefab de botão):**
   * Os 4 botões (`16` GameObjects no total) são cópias manuais de cena, não instâncias de um Prefab `MenuButton.prefab`. Qualquer ajuste visual de layout, fonte ou parâmetros do `MenuButtonAnimator` exige editar 4 objetos separadamente.
   * Todos os 4 `Button` usam `m_Transition: 0 (None)` (correto, pois `MenuButtonAnimator` controla o visual) e `m_Navigation.m_Mode: 3 (Automatic)` com `m_WrapAround: 0` (para listas verticais de menu, `Vertical` explícito ou com `Wrap Around` evita saltos acidentais de foco quando novos elementos laterais entrarem na tela).
4. **Descompasso entre `UIPanel` e `MainMenuController`:**
   * `MenuContainer` tem `UIPanel` configurado com `defaultSelectedObject: Btn_Play` (`fadeDuration: 0.25`), mas `MainMenuController` não tem referência para `UIPanel` — referencia apenas `menuCanvasGroup` diretamente e não referencia `OptionsPanel` nem `CreditsPanel` ainda.

---

### 3. Cena `PrototipoMove` — [PrototipoMove.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/PrototipoMove.unity)
* **Build Settings:** **DESABILITADA (`enabled: 0`)** em [EditorBuildSettings.asset](file:///c:/Users/User/Documents/Unity/PrototipoMove/ProjectSettings/EditorBuildSettings.asset#L14-L16)!
* **Finalidade:** Arena graybox 3D para prototipação de movimentação em 3ª pessoa, sprint, pulo, animações e câmera dupla (TPC / Over-the-Shoulder) com colisão.

#### Hierarchy Completa e Componentes (Confirmada ao Vivo + YAML)
| Caminho na Hierarchy | Ativo | Layer / Tag | Static | Componentes | Papel Arquitetural |
| :--- | :---: | :---: | :---: | :--- | :--- |
| `Lighting` | Sim | `Default` / `Untagged` | `0` | `Transform` | Agrupador de iluminação/pós-processamento. |
| `├── Directional Light` | Sim | `Default` / `Untagged` | `0` | `Transform`, `Light` (`Intensity: 2`, `5000K`, `Soft Shadows`), `UniversalAdditionalLightData` | Luz direcional principal. |
| `└── Global Volume` | Sim | `Default` / `Untagged` | `0` | `Transform`, `Volume` (`sharedProfile: SampleSceneProfile`) | Pós-processamento URP (Tonemapping ACES/Neutral, Bloom `0.25`, Vignette `0.2`). |
| `Environment` | Sim | `Default` / `Untagged` | `0` | `Transform` | Agrupador da geometria do nível. |
| `├── Level_Circuit` | Sim | `Default` / `Untagged` | `0` | `Transform` | Sub-agrupador de obstáculos de teste. |
| `│   ├── Barrier_Prefab` (×4) | Sim | `Environment (6)` | `0` | Instâncias de [Barrier_Prefab.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Environment/Barrier_Prefab.prefab) (`MeshFilter`, `MeshRenderer`, `BoxCollider`) | Barreiras baixas (`4×1×1m`) de colisão/salto. |
| `│   └── Wall_Prefab` (×3) | Sim | `Environment (6)` | `0` | Instâncias de [Wall_Prefab.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Environment/Wall_Prefab.prefab) (`MeshFilter`, `MeshRenderer`, `BoxCollider`) | Paredes e teto (`Wall_Prefab (2)` rotacionado `90°` em X a `y=3.75m` para testar teto!). |
| `└── Floor` | Sim | `Environment (6)` | `0` | `Transform` (`Scale: 5,1,5`), `MeshFilter` (Plane), `MeshRenderer` (`M_Graybox_Floor`), `MeshCollider` (`Convex: 0`) | Piso plano de `50m × 50m`. |
| `Interactables` | Sim | `Default` / `Untagged` | `0` | `Transform` | Container vazio para futuros interagíveis. |
| `--- GAMEPLAY ---` | Sim | `Default` / `Untagged` | `0` | `Transform` | Objeto divisor vazio na raiz (inconsistente com o padrão de pastas de `Lighting`/`Environment`). |
| `Player` | Sim | `Default (0)` / **`Untagged`** | `0` | `Transform` (`0, 1, 0`), `CharacterController` (`h=2, r=0.5, skin=0.08, center=0,0,0`), `PlayerMovement`, `PlayerAnimator` | Objeto raiz do jogador (não é Prefab). |
| `└── Hero_Ice` (Prefab) | Sim | `Default (0)` / `Untagged` | `0` | Instância de [Hero_Ice.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/Pack_Heros/Prefabs/Hero_Ice.prefab) (`localPos.y = -1.08`), contendo `Hero_Ice_Body` (`Animator`) + `Char_ice_armature` (**13 `CapsuleCollider` ativos nos ossos!**) + `Char_ice_mesh` (`SkinnedMeshRenderer`) | Modelo visual e esqueleto animado do personagem. |
| `Main Camera` | Sim | `Default` / `MainCamera` | `0` | `Transform`, `Camera` (`FOV: 60`, `Near: 0.3`, **`Far: 25`**), `AudioListener`, `UniversalAdditionalCameraData` (`PostProcessing: 1`, `SMAA`), `ThirdPersonCamera` | Câmera 3ª pessoa com colisão, bob e FOV dinâmico. |

#### Inspeção Minuciosa dos Inspectors (`PrototipoMove`)
* **Divergência entre defaults de código e valores serializados em `ThirdPersonCamera`:**
  * `initialPitch`: `10` na cena vs. `0f` no script.
  * `cameraRadius`: `0.25` na cena vs. `0.35f` no script *(nota: `near clip plane` da câmera é `0.3` — maior que `cameraRadius: 0.25`! Em ângulos rasos contra paredes, o plano near de `0.3m` pode atravessar a parede por `5cm` antes da esfera de `0.25m` colidir!)*.
  * `sprintBobFrequency`: `14` na cena vs. `6.5f` no script; `bobSmoothSpeed`: `10` na cena vs. `8f` no script.
  * `collisionLayers`: `64` (`1 << 6`, exclusivamente layer `Environment`).
* **Overrides na instância `Hero_Ice`:**
  * `m_LocalPosition.y = -1.08`, `Animator.m_Controller = Player_AC`, `Animator.m_ApplyRootMotion = 0` (excelente override: no prefab original `Hero_Ice.prefab` o `m_ApplyRootMotion` estava `1`, o que causaria drift da malha em relação ao `CharacterController`).
  * Porém, **nenhum override desativou os 13 `CapsuleCollider` internos dos ossos `CC_Base_*`**.
* **Inconsistência de Organização na Raiz:** `Lighting`, `Environment` e `Interactables` funcionam como *containers pais*, enquanto `--- GAMEPLAY ---` é um *separador vazio* com `Player` e `Main Camera` soltos na raiz.

---

## C. Análise da Arquitetura (Pastas, Código, Dados e `_Core`)

### 1. Organização de Pastas, Nomenclatura e Recursos Não Utilizados (Etapa 1)
* **Ponto forte:** Isolar todo o conteúdo autoral em `Assets/_Project/` separado de pacotes de terceiros (`Assets/Pack_Heros`, `Assets/TextMesh Pro`) é padrão de mercado.
* **Desvios identificados:**
  1. **Arquivos fora de `Assets/_Project/`:** `Assets/InputSystem_Actions.inputactions` e `Assets/Settings/` (assets URP e `SampleSceneProfile.asset`, que é usado diretamente pela cena `PrototipoMove.unity`!) estão soltos fora de `Assets/_Project/`.
  2. **Ausência de Assembly Definitions (`.asmdef`):** Não existe nenhum `.asmdef` em `Assets/_Project`. Todos os scripts compilam em um único `Assembly-CSharp.dll`, o que impede impor barreiras reais de dependência pelo compilador (ex.: impedir que `PrototipoMove.Core` dependa acidentalmente de `PrototipoMove.UI` ou `PrototipoMove.Player`) e aumenta o tempo de recompilação conforme o projeto cresce.
  3. **Inconsistência nos namespaces das regras vs. código:** `PlayerMovement` e `PlayerAnimator` usam `PrototipoMove.Player`, e `ThirdPersonCamera` usa `PrototipoMove.Camera` (bons nomes!), mas esses dois namespaces ainda não estão documentados na lista da regra [unity-git-guardrails.md](file:///c:/Users/User/Documents/Unity/PrototipoMove/.agent/rules/unity-git-guardrails.md#L17).
  4. **Pastas vazias:** `Assets/_Project/Interactables` e `Assets/_Project/Core/Prefabs`.
  5. **Assets comprovadamente não referenciados pelo jogo (`_Project` + `ProjectSettings`):**
     * Em `Assets/Pack_Heros/`: `HeroScene.unity`, `Hero_Fire.prefab`, `Hero_Nature.prefab`, `Hero_Rock.prefab`, todos os modelos/animações/controllers de `Fire`, `Nature` e `Rock`, além de `Ice_AC.controller`, `Ice_Attack.anim`, `Ice_Death.anim` e `Ground.mat`/`Ground.png` (~38 arquivos de pacote de terceiros; aceitável manter durante prototipação, mas não devem ir para repositório final sem curadoria).
     * Em `Packages/manifest.json`: `com.unity.visualscripting`, `com.unity.timeline`, `com.unity.multiplayer.center`, `com.unity.collab-proxy` (Unity VCS ativo na toolbar mesmo usando Git) e `com.unity.ai.navigation` (nenhum NavMesh em uso) aumentam tempo de abertura do projeto e compilação de pacotes.
  6. **Higiene de Git (`.gitignore`):** [`.gitignore`](file:///c:/Users/User/Documents/Unity/PrototipoMove/.gitignore#L11) ignora `*.sln`, mas o Unity 6.3 / Visual Studio moderno gera `PrototipoMove.slnx`, que acabou **rastreado no Git** junto com `.vsconfig`. A pasta `ProfilerCaptures/` também não consta no `.gitignore`.

### 2. Arquitetura de Código C# (Etapa 4)
* **Qualidade geral de implementação:** Código limpo, legível, enxuto (KISS), sem heranças profundas desnecessárias e com boas práticas de C# para Unity (`Try/Catch` em I/O de arquivo, `SanitizeSettings` contra JSON adulterado/corrompido, `[RequireComponent]` nos lugares certos, `Mathf.Exp` para interpolação frame-rate independent).
* **Problemas estruturais de acoplamento e responsabilidade:**
  1. **Fachada `GameCore` vs. Múltiplos Singletons:** [GameCore.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/GameCore.cs#L9-L12) expõe `GameCore.Instance.FrameRate` e `GameCore.Instance.Settings`, mas [FrameRateManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/FrameRateManager.cs#L7) e [SettingsManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/SettingsManager.cs#L10) também expõem seus próprios `Instance` públicos (e `IntroManager` acessa `SettingsManager.Instance` direto). Isso duplica pontos globais de acesso.
  2. **Acoplamento direto `ThirdPersonCamera -> PlayerMovement`:** [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/ThirdPersonCamera.cs#L50-L51) faz `target.GetComponent<CharacterController>()` e `target.GetComponent<PlayerMovement>()` para ler `velocity`, `isGrounded` e `IsSprinting`. Funciona bem no escopo atual de protótipo, mas acopla `PrototipoMove.Camera` diretamente a `PrototipoMove.Player` (se a câmera precisar focar outro alvo, veículo ou cutscene, perde a abstração).
  3. **`ThirdPersonCamera` acumula 4 responsabilidades:** (a) órbita e transição TPC/Shoulder, (b) colisão física tripla por `SphereCast`, (c) efeitos procedurais de sprint (head-bob + FOV), e (d) **gerenciamento global de trava de cursor (`Escape` / clique esquerdo)**. Gerenciar `Escape` dentro da câmera causará conflito imediato assim que existir um `PauseMenu` na cena de gameplay!

### 3. Arquitetura de Dados e Hardcode (Etapa 5)
* **Onde o desacoplamento de dados acertou:** O par [GameSettingsConfig.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/GameSettingsConfig.cs) (`ScriptableObject` imutável de fábrica) + [SettingsData.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/SettingsData.cs) (DTO serializável clonável) + [SettingsManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/SettingsManager.cs) (persistência JSON + sanitização + evento `OnSettingsApplied`) é **padrão profissional excelente**.
* **Onde o desacoplamento ainda não se concretizou (Hardcodes reais):**
  1. **Teclas físicas hardcoded no código de gameplay e câmera:** `Keyboard.current.wKey/aKey/sKey/dKey/leftShiftKey/spaceKey/vKey/escapeKey` e `Mouse.current.leftButton/delta` espalhados em `PlayerMovement` e `ThirdPersonCamera`, impedindo rebinding, suporte a controle e bloqueio limpo de input por contexto (UI vs. Gameplay).
  2. **Nomes de cenas hardcoded como `string`:** `"01_MainMenu"` em `IntroManager.cs` e ausência de catálogo/constantes centralizadas de cenas para `MainMenuController`.
  3. **Configurações de Gameplay e Câmera presas nas instâncias de cena:** Como `Player` e `Main Camera` em `PrototipoMove.unity` não são Prefabs nem consomem um `PlayerMovementConfig` / `CameraConfig` (`ScriptableObject`), se você criar uma segunda fase (`02_Level01.unity`), qualquer ajuste fino de velocidade, gravidade, FOV ou bob exigirá abrir todas as cenas e reeditar valores manualmente (já há divergência hoje entre os defaults de `ThirdPersonCamera.cs` e os valores serializados em `PrototipoMove.unity`!).
  4. **Estilos visuais de botão duplicados 4× na cena `01_MainMenu`:** Cores, escalas e velocidade de transição de `MenuButtonAnimator` estão serializados individualmente em cada um dos 4 botões.
  * *(Nota justa: constantes técnicas como `SnapThreshold = 0.001f`, margem de `0.05f` do `SphereCast` contra parede/teto e `-2f` de adesão ao solo do `CharacterController` são constantes matemáticas/físicas legítimas — não precisam virar `ScriptableObject`.)*

### 4. Auditoria Profunda do `_Core.prefab` em `Resources` (Etapa 6)
Investigando [CoreBootstrapper.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/CoreBootstrapper.cs), [GameCore.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/GameCore.cs) e [_Core.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Resources/_Core.prefab) sem pressupor correção prévia:

* **Como carrega e inicializa:** `CoreBootstrapper.EnsureCoreExists()` usa `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]`. Na Unity, esse hook dispara **uma única vez no boot**, **antes** do `Awake()` de qualquer objeto da primeira cena. O `Object.Instantiate(corePrefab)` dispara `GameCore.Awake()` de forma **síncrona e imediata**, que executa `FrameRate.Initialize()` antes de `Settings.Initialize(FrameRate)` — eliminando qualquer corrida de `Script Execution Order`.
* **Risco de duplicação entre cenas:** **Muito baixo / controlado.** `BeforeSceneLoad` não reexecuta ao trocar de cena, nenhuma das 3 cenas possui `_Core` na Hierarchy, e `GameCore.Awake()` destrói qualquer eventual duplicata antes de rodar `InitializeSubsystems()`.
* **Usar `Resources/_Core.prefab` é adequado ou existe alternativa superior?**
  * A pasta `Resources` é problemática quando usada para **assets pesados** (texturas, vídeos, áudios, dezenas de prefabs de fase), pois infla o índice de startup e impede gerenciamento fino de memória.
  * Porém, para **um único prefab leve de Bootstrap** (75 linhas YAML, 3 scripts e 1 `ScriptableObject` de 25 linhas que permanece vivo durante 100% da execução), o padrão *Auto-Bootstrapper via `BeforeSceneLoad` + `Resources`* é **uma das melhores práticas da indústria Indie/AA em Unity**, porque permite dar **Play direto em qualquer cena no Editor** (`PrototipoMove`, `01_MainMenu` ou `00_Intro`) com todos os serviços globais já inicializados.
  * Alternativas como **Addressables** para o `_Core` introduziriam carregamento assíncrono (`async`), destruindo a garantia de que `GameCore.Instance` já existe de forma síncrona no `Awake()` dos objetos de cena. E uma cena `00_Boot` obrigatória exigiria tooling extra de Editor (`playModeStartScene`) para não quebrar testes rápidos de fase.
  * **Veredito:** **Arquitetura APROVADA e recomendada para manter**, com **duas salvaguardas**:
    1. **Regra de ouro:** `_Core.prefab` **jamais** deve referenciar assets pesados de mídia/arte diretamente.
    2. **Simetria de teardown:** Adicionar limpeza de `Instance = null` em `OnDestroy()` também em `GameCore` e `FrameRateManager` (como já existe em `SettingsManager`), garantindo suporte futuro a *Fast Enter Play Mode* (sem Domain Reload).

---

## D. Decisões Arquiteturais Aprovadas (O Que Preservar)

1. **Auto-Bootstrap Determinístico (`CoreBootstrapper` + `GameCore`):** Inicialização síncrona em `BeforeSceneLoad` com ordem explícita (`FrameRate` → `Settings`) sem depender de configuração frágil de *Script Execution Order*.
2. **Separação `GameSettingsConfig` (Fábrica) vs. `SettingsData` (Estado Runtime/JSON) + `SanitizeSettings`:** Protege o jogo contra arquivos `settings.json` editados manualmente ou corrompidos e evita mutar o `ScriptableObject` em disco/Editor.
3. **Fonte Única de Verdade de Foco em `MenuButtonAnimator` + Early-Exit em Repouso:** Unificar hover do mouse e seleção de teclado no `EventSystem.current.SetSelectedGameObject` ([MenuButtonAnimator.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/MainMenu/MenuButtonAnimator.cs#L189-L198)) resolveu de forma limpa a duplicidade visual entre mouse e teclado, e o `if (!_isAnimating) return;` evita *Canvas rebuild* desnecessário em repouso.
4. **Sub-Canvases isolados com `UIPanel` desativando `Canvas.enabled` em vez de `GameObject.SetActive(false)`:** Excelente prática de performance de uGUI — esconde o painel com zero custo de renderização sem disparar picos de GC/`OnDisable` pesado na árvore inteira de UI.
5. **Engenharia defensiva do `IntroManager`:** Aquecimento de frames estáveis (`WaitForEngineStabilization`), espera real pelo primeiro frame na GPU via `frameReady` (desligando `sendFrameReadyEvents` logo em seguida para poupar CPU), `VideoAudioOutputMode.Direct` sincronizado manualmente com `masterVolume` e timeouts contra travamento de codec.
6. **Matemática de interpolação e física defensiva:** Uso de `1f - Mathf.Exp(-speed * dt)` em rotação, câmera e UI; zeramento de velocidade vertical ao bater no teto (`CollisionFlags.Above`); `ApplyDisplayMode` protegido por `#if !UNITY_EDITOR` e verificação de mudança real de `FullScreenMode`.
7. **Configuração base do repositório Unity:** `Force Text` + `Visible Meta Files` + `Active Input Handler = Input System Package (New)` (sem custo duplicado do Input Manager legado).

---

## E. Problemas Encontrados (Comprovados e Riscos Técnicos)

### E.1 — Cena `PrototipoMove.unity` desabilitada no Build Settings e Menu Principal desconectado
* **Identificação / Localização:** [EditorBuildSettings.asset](file:///c:/Users/User/Documents/Unity/PrototipoMove/ProjectSettings/EditorBuildSettings.asset#L14-L16) e [MainMenuController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/MainMenu/MainMenuController.cs#L99-L117).
* **Descrição técnica:** *(Problema Comprovado)* `PrototipoMove.unity` está com `enabled: 0` na lista de cenas de build, e os 4 callbacks de `MainMenuController` (`OnPlayClicked`, `OnOptionsClicked`, `OnCreditsClicked`, `OnQuitClicked`) contêm apenas `Debug.Log`.
* **Consequência prática:** Não há fluxo completo jogável na Build (`Intro → Menu → Gameplay`), e qualquer chamada de `SceneManager.LoadScene("PrototipoMove")` falhará na Build standalone enquanto `enabled` for `0`.
* **Gravidade:** **Crítica** *(para entrega/build do loop vertical)*.
* **Correção recomendada:** Habilitar `PrototipoMove.unity` (`enabled: 1`) no `EditorBuildSettings` e conectar o carregamento de cena (com fade-out e proteção contra duplo clique) no `MainMenuController`.
* **Justificativa técnica:** Garante paridade entre testes no Editor e executável final.

---

### E.2 — Perda total de navegação por Teclado/Gamepad no `01_MainMenu` ao clicar fora dos botões
* **Identificação / Localização:** `EventSystem` → `InputSystemUIInputModule` em [01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity#L1831) (`m_DeselectOnBackgroundClick: 1`, `m_FirstSelected: {fileID: 0}`), confirmado no código-fonte de `InputSystemUIInputModule.cs` (linhas 657-658 e 859).
* **Descrição técnica:** *(Bug Comprovado)* Com `m_DeselectOnBackgroundClick = true`, qualquer clique esquerdo do mouse em área vazia do menu define `EventSystem.current.currentSelectedGameObject = null`. Quando `currentSelectedGameObject` é `null`, `ProcessNavigation` executa `ExecuteEvents.Execute(null, ...)` e descarta todos os eventos de `Navigate` e `Submit`.
* **Consequência prática:** Um único clique fora dos botões "mata" permanentemente o teclado (`WASD`/Setas/`Enter`) e o controle (D-Pad/Analógico/`A`) no menu até que o usuário passe o cursor do mouse manualmente sobre algum botão.
* **Gravidade:** **Alta**.
* **Correção recomendada:** Desativar `Deselect On Background Click` (`m_DeselectOnBackgroundClick = 0`) no `InputSystemUIInputModule` de `01_MainMenu` **e** adicionar recuperação automática de foco no controlador de UI caso `currentSelectedGameObject == null` ao receber input de navegação.
* **Justificativa técnica:** Padrão obrigatório de certificação de UI para PC/Console com suporte híbrido Mouse + Teclado/Gamepad.

---

### E.3 — Quebra da arquitetura de dados: `ThirdPersonCamera` ignora `SettingsManager` (`cameraSensitivity` e `invertYAxis`)
* **Identificação / Localização:** [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/ThirdPersonCamera.cs#L16-L20) (e linhas 138-141) vs. [SettingsManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/SettingsManager.cs#L16-L18).
* **Descrição técnica:** *(Problema Comprovado)* `GameSettingsConfig`, `SettingsData` e `SettingsManager` implementam persistência, sanitização e evento `OnSettingsApplied` para `cameraSensitivity` (`0.2` a `3.0`, padrão `1.0`) e `invertYAxis`. Contudo, `ThirdPersonCamera` nunca consulta `SettingsManager`, não assina `OnSettingsApplied` (nem remove assinatura em `OnDestroy`), usa apenas `mouseSensitivity = 0.15f` local e não implementa inversão do eixo Y.
* **Consequência prática:** Ao construir os sliders/toggles do `OptionsPanel`, alterar sensibilidade da câmera ou inversão do eixo Y salvará no JSON mas terá **efeito zero** no gameplay.
* **Gravidade:** **Alta**.
* **Correção recomendada:** Tratar `mouseSensitivity` (`0.15f`) em `ThirdPersonCamera` como ganho base por pixel (`baseMouseSensitivity`) e multiplicá-lo por `settings.cameraSensitivity`, aplicando `invertYAxis` no sinal do `pitch`, lendo `SettingsManager.Instance.CurrentSettings` no `Start`/`OnEnable` e assinando/desassinando `OnSettingsApplied`.
* **Justificativa técnica:** Fecha o ciclo ponta a ponta da arquitetura de dados desacoplada já construída no `_Core` sem distorcer a escala de pixels do delta do mouse.

---

### E.4 — 13 `CapsuleCollider` ativos sem `Rigidbody` nos ossos animados de `Hero_Ice`
* **Identificação / Localização:** [Hero_Ice.prefab](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/Pack_Heros/Prefabs/Hero_Ice.prefab#L640-L5094) instanciado sob `Player` em [PrototipoMove.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/PrototipoMove.unity#L128-L192).
* **Descrição técnica:** *(Problema Comprovado de Física/Performance)* Existem **13 `CapsuleCollider` habilitados** (`m_IsTrigger: 0`, layer `Default`) presos aos ossos `CC_Base_*` do esqueleto de `Hero_Ice`, sem nenhum `Rigidbody` nos ossos ou no pai (`CharacterController` não é `Rigidbody`). No PhysX da Unity, todo `Collider` sem `Rigidbody` é tratado como **Static Collider**.
* **Consequência prática:** Como o `Animator` move esses 13 ossos todo frame, o PhysX sofre atualização contínua de 13 colisores estáticos a cada frame (anti-pattern clássico de performance física na Unity) e qualquer futuro raycast/overlap de gameplay que inclua a layer `Default` colidirá contra cápsulas enormes de cloth/ragdoll nos membros em vez do `CharacterController`.
* **Gravidade:** **Alta**.
* **Correção recomendada:** Criar um Prefab próprio do projeto (`Assets/_Project/Player/Player.prefab`) — ou variante controlada — removendo/desativando os 13 `CapsuleCollider` dos ossos enquanto não houver sistema de ragdoll/hitboxes dedicado (e, caso hitboxes sejam necessárias no futuro, usar `Rigidbody` `isKinematic = true` em layer dedicada `Hitbox` excluída da matriz geral).
* **Justificativa técnica:** Elimina overhead de broadphase do PhysX e isola a colisão de locomoção exclusivamente no `CharacterController`.

---

### E.5 — `InputSystem_Actions.inputactions` ignorado por código e cenas (Polling físico hardcoded)
* **Identificação / Localização:** [InputSystem_Actions.inputactions](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/InputSystem_Actions.inputactions), [PlayerMovement.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/PlayerMovement.cs#L34-L60), [ThirdPersonCamera.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Camera/ThirdPersonCamera.cs#L101-L142), e `InputSystemUIInputModule` em [00_Intro.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/00_Intro.unity#L469) e [01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity#L1820).
* **Descrição técnica:** *(Problema Comprovado)* O projeto registra `InputSystem_Actions.inputactions` no `EditorBuildSettings`, mas nenhum script ou `EventSystem` o consome: `PlayerMovement` e `ThirdPersonCamera` leem teclas fixas via `Keyboard.current`/`Mouse.current`, e os `EventSystem` apontam para o `DefaultInputActions` interno do pacote da Unity. Além disso, `ThirdPersonCamera` captura `Escape` e clique esquerdo diretamente no `LateUpdate`.
* **Consequência prática:** Sem suporte a Gamepad nem às setas do teclado no gameplay, impossibilidade de rebinding futuro, alterações no `.inputactions` não surtem efeito no jogo, e a lógica de `Escape`/clique na câmera entrará em conflito direto quando houver menu de Pause ou UI interativa na cena 3D (clicar em um botão de Pause retravaria o cursor na câmera!).
* **Gravidade:** **Média-Alta**.
* **Correção recomendada:** Mover `InputSystem_Actions.inputactions` para `Assets/_Project/Core/Input/` (ou `Assets/_Project/Input/`), apontar os `InputSystemUIInputModule` para ele, criar um serviço/leitor fino de Input (`InputReader`) consumindo os Action Maps `Player` e `UI`, e retirar o controle de `Escape`/cursor de dentro de `ThirdPersonCamera`.
* **Justificativa técnica:** Centraliza controle de dispositivos, habilita Gamepad nativamente e permite alternar entre Action Map `Player` e `UI` (Pause) sem conflitos de entrada.

---

### E.6 — Loop aéreo em `Ice_Jump.anim` (`m_LoopTime: 1`) e gatilho instável `AnyState -> !IsGrounded`
* **Identificação / Localização:** `Ice_Jump.anim` (linha 16440: `m_LoopTime: 1`), [Player_AC.controller](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/Player_AC.controller#L84-L108) e [PlayerMovement.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Player/PlayerMovement.cs#L93-L107).
* **Descrição técnica:** *(Problema Comprovado + Risco Comportamental em Rampas)*
  1. *(Comprovado)* `Ice_Jump.anim` está marcado com `m_LoopTime: 1`. Em saltos longos ou quedas de plataformas mais altas, o personagem repete o ciclo inteiro de pulo no ar.
  2. *(Risco técnico em geometria inclinada)* `AnyState -> Ice_Jump` dispara em `0.05s` apenas com `IsGrounded == false`. Como `CharacterController.isGrounded` frequentemente oscila para `false` por 1–2 frames ao descer rampas/degraus quando a velocidade vertical de adesão é apenas `-2f`, o personagem pode disparar micro-transições de pulo ao caminhar em declives.
* **Consequência prática:** Animação de salto repetindo no ar em quedas e risco de "engasgos" visuais da pose de pulo ao introduzir rampas/escadas no level design.
* **Gravidade:** **Média**.
* **Correção recomendada:** Desativar `Loop Time` em uma cópia própria do clipe de pulo (ou não modificar o pack original se quiser preservá-lo intacto, duplicando para `Assets/_Project/Player/Animations/`) e adicionar um pequeno *grounded grace timer / coyote time* (`~0.08s–0.12s`) antes de reportar `IsGrounded = false` ao `Animator` (além de trigger explícito `Jump` para o impulso inicial).
* **Justificativa técnica:** Prática padrão em controladores 3D com `CharacterController` para estabilizar animações de locomoção e estado aéreo.

---

### E.7 — Recorte prematuro da câmera (`Far Clip = 25m` vs. Piso `50m` e `ShadowDistance = 50m`), `Near Clip > cameraRadius` e Duplo Anti-Aliasing (`4x MSAA` + `SMAA`)
* **Identificação / Localização:** `Main Camera` e `RenderSettings` em [PrototipoMove.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/PrototipoMove.unity#L17-L22) (e linhas 229, 251-252, 265, 310, 354) + [PC_RPAsset.asset](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/Settings/PC_RPAsset.asset#L28-L58).
* **Descrição técnica:** *(Problema Comprovado)*
  1. `Main Camera` tem `far clip plane: 25`, menor que a dimensão do próprio `Floor` (`50m × 50m`, diagonal `70.7m`) e metade do `m_ShadowDistance: 50` do `PC_RPAsset` (desperdiçando resolução de 4 cascatas de sombra em área invisível).
  2. `Linear Fog` (`10m–22m`, cinza `#808080`) encobre a geometria, mas aos `25m` a malha desaparece abruptamente contra o `Default-Skybox` azul (que não recebe fog de geometria), gerando recorte visual duro no horizonte.
  3. `near clip plane` é `0.3m`, porém `ThirdPersonCamera.cameraRadius` na cena foi reduzido para `0.25m` (`0.25 < 0.30`), permitindo clipping de `5cm` do frustum em paredes próximas.
  4. `4x MSAA` (`PC_RPAsset` + `Camera`) e `SMAA` (`UniversalAdditionalCameraData`) estão ativos ao mesmo tempo.
* **Consequência prática:** Artefato visual de corte do cenário contra o céu, perda de nitidez de sombras próximas, risco de ver através de paredes em colisão de câmera e custo redundante de GPU em anti-aliasing.
* **Gravidade:** **Média**.
* **Correção recomendada:** Aumentar `far clip plane` (ex.: `100m–200m`, ou usar `Solid Color` igual à cor do Fog se a estética for neblina fechada), alinhar `near clip plane` para `0.1m` (menor que `cameraRadius = 0.25m`, conforme o próprio comentário da linha 25 de `ThirdPersonCamera.cs` previa!), e escolher **um** método de AA (ex.: `MSAA 4x` sem SMAA, ou `MSAA Off` + `SMAA`/`TAA`).
* **Justificativa técnica:** Coerência matemática entre frustum, colisão esférica de câmera, fog e orçamento de sombras do URP.

---

### E.8 — Desalinhamento vertical nos botões `JOGAR` e `CRÉDITOS` por `\n` extras serializados
* **Identificação / Localização:** `Btn_Play/Label` ([01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity#L179-L181)) e `Btn_Credits/Label` ([01_MainMenu.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/01_MainMenu.unity#L2257)).
* **Descrição técnica:** *(Problema Comprovado)* `m_text` contém `'JOGAR\n\n'` e `"CRÉDITOS\n"`, enquanto `OPÇÕES` e `SAIR` não têm quebras de linha.
* **Consequência prática:** Com alinhamento vertical centralizado (`Middle`), os textos de `JOGAR` e `CRÉDITOS` ficam deslocados para o topo do botão em relação aos demais.
* **Gravidade:** **Baixa-Média** *(polimento visual imediato de UI)*.
* **Correção recomendada:** Remover os `\n` finais deixando exatamente `"JOGAR"` e `"CRÉDITOS"`.
* **Justificativa técnica:** Consistência métrica de tipografia no menu principal.

---

### E.9 — Contorno do `UIPanel` no `MainMenuController`, roubo de foco por cursor estacionário e ausência de `ISubmitHandler`
* **Identificação / Localização:** [MainMenuController.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/MainMenu/MainMenuController.cs#L12-L97), [UIPanel.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Shared/UIPanel.cs) e [MenuButtonAnimator.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/MainMenu/MenuButtonAnimator.cs#L9-L16).
* **Descrição técnica:** *(Problemas Comprovados)*
  1. `MainMenuController` manipula `menuCanvasGroup` diretamente em vez de usar o componente `UIPanel` já presente em `MenuContainer`, `OptionsPanel` e `CreditsPanel`.
  2. Se o cursor do mouse já estiver parado sobre outro botão durante o `fadeInDuration` (`0.7s`), quando `fadeOverlay` desativa e `blocksRaycasts` ativa no fim da coroutine, o `EventSystem` dispara `OnPointerEnter` no frame seguinte sem movimento real do mouse, sobrescrevendo `firstSelectedButton` (`Btn_Play`).
  3. `MenuButtonAnimator` não implementa `ISubmitHandler`, omitindo feedback visual de clique ao confirmar com `Enter`/`Space`/Gamepad.
* **Consequência prática:** Duplicidade de controle de estado nos painéis do menu, foco inicial imprevisível dependendo de onde o mouse repousava, e botões "mudos" visualmente ao confirmar pelo teclado/controle.
* **Gravidade:** **Baixa-Média**.
* **Correção recomendada:** Orquestrar `MenuContainer`, `OptionsPanel` e `CreditsPanel` exclusivamente via `UIPanel` em `MainMenuController`, ignorar `OnPointerEnter` se o delta do ponteiro for zero no frame de desbloqueio (ou só transferir foco em movimento real do mouse), e adicionar `ISubmitHandler` com pulso curto de `pressedScale`/`pressedGlowAlpha`.
* **Justificativa técnica:** Reaproveita o componente compartilhado `UIPanel` já criado e garante UX uniforme entre mouse, teclado e controle.

---

### E.10 — Pivô do `Player` na cintura (`y = 1.0`), falta de Prefab/Tag/Layer do Player e `Floor` com `MeshCollider` sem `Static`
* **Identificação / Localização:** `Player` e `Environment` em [PrototipoMove.unity](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Scenes/PrototipoMove.unity#L600-L655) (e linhas 1048-1141).
* **Descrição técnica:** *(Problema Arquitetural Comprovado)*
  1. `Player` tem origem no centro da cápsula (`y = 1.0`, `CharacterController.center = 0,0,0`), exigindo offset manual `y = -1.08` em `Hero_Ice` e elevando o pivô de `ThirdPersonCamera` para `y = 2.2m`.
  2. `Player` não está salvo como Prefab em `Assets/_Project/Player/`, usa `Tag: Untagged` (em vez de `Player`) e Layer `Default (0)`.
  3. `Floor` plano usa `MeshCollider` não-convexo de espessura zero em vez de `BoxCollider`, e nenhum objeto de `Environment` possui `StaticEditorFlags`.
* **Consequência prática:** Dificulta mecânicas de agachar (`Crouch`), triggers que identificam a tag `Player`, reutilização do jogador em novas fases, baking futuro de iluminação/oclusão/NavMesh e robustez contra tunneling no piso.
* **Gravidade:** **Média**.
* **Correção recomendada:** Padronizar pivô do `Player` nos pés (`y = 0`, `CharacterController.center = (0, 1.0, 0)`, `Hero_Ice.localPosition = (0, -0.08, 0)` ou `(0,0,0)`), definir `Tag = Player` e Layer dedicada `Player`, extrair `Player.prefab`, trocar o `MeshCollider` do `Floor` por `BoxCollider` com espessura (ex.: `y = 0.5m`) e marcar geometria estática do nível como `Static`.
* **Justificativa técnica:** Convenção universal em estúdios 3D para personagens humanoides e geometria estática de nível.

---

### E.11 — Pequenos detalhes em `IntroManager`, Singletons de `_Core`, Câmeras 2D e `.gitignore`
* **Identificação / Localização:**
  * [IntroManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/UI/Intro/IntroManager.cs#L187-L238): falta `null-check` em `videoDisplay`/`logoDisplay` dentro de `PlayVideoItem`/`PlayImageItem` (embora `Awake` os tenha), e o vídeo inicia `Play()` antes do `FadeIn` de `0.8s` e faz `FadeOut` de `0.8s` sobre o último frame já encerrado.
  * [GameCore.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/GameCore.cs) e [FrameRateManager.cs](file:///c:/Users/User/Documents/Unity/PrototipoMove/Assets/_Project/Core/Scripts/FrameRateManager.cs): sem `OnDestroy()` limpando `Instance = null` (assimétrico em relação a `SettingsManager.cs`) e tripla exposição de singletons.
  * Câmeras de `00_Intro` e `01_MainMenu`: `CullingMask = Everything` e `RenderShadows = On` em cenas puramente 2D Overlay, além de `m_RequireOpaqueTexture: 1` ativo globalmente no `PC_RPAsset` sem shader que o consuma.
  * [`.gitignore`](file:///c:/Users/User/Documents/Unity/PrototipoMove/.gitignore): falta `*.slnx`, `.vsconfig` (se desejado local) e `/[Pp]rofiler[Cc]aptures/`.
* **Gravidade:** **Baixa**.

---

## F. Melhorias Recomendadas (Evolução Padrão Indie / AAA Proporcional ao Escopo)

1. **Modularização com Assembly Definitions (`.asmdef`):**
   * Criar `PrototipoMove.Core.asmdef`, `PrototipoMove.Player.asmdef`, `PrototipoMove.Camera.asmdef` e `PrototipoMove.UI.asmdef` para blindar dependências em tempo de compilação (garantindo que `Core` nunca dependa de `UI` ou `Player`) e acelerar recompilações incrementais.
2. **Prefab `MenuButton.prefab` + `MenuButtonStyleConfig` (`ScriptableObject`):**
   * Transformar os botões de `01_MainMenu` em instâncias de um único Prefab reutilizável (que também servirá para os botões de `OptionsPanel`, `CreditsPanel` e futuro `PauseMenu`), centralizando cores, durações e escalas em um `ScriptableObject` de tema visual.
3. **`ScriptableObjects` de Tuning para Player e Câmera (`PlayerMovementConfig` / `CameraConfig`):**
   * Mover parâmetros de design (`moveSpeed`, `sprintSpeed`, `jumpHeight`, `gravity`, offsets de câmera, limites de pitch, FOV boost) para assets em `Assets/_Project/Player/Configs/` e `Assets/_Project/Camera/Configs/`, permitindo ajustar o *game feel* sem sujar cenas (`.unity`) no Git!
4. **Integração de `AudioMixer` no `_Core`:**
   * Criar um `MainAudioMixer.mixer` com grupos `Master`, `Music` e `SFX` expostos em decibéis (`Mathf.Log10(Mathf.Max(0.0001f, v)) * 20f`), dando função real aos campos `musicVolume` e `sfxVolume` que já existem em `SettingsData` e `DefaultGameSettings.asset`!
5. **Opção de "Pular Intro" (`Skip Intro`) em `00_Intro`:**
   * Permitir pular item ou sequência com `Space`/`Enter`/`Escape`/botão `A` (opcionalmente após a primeira abertura ou segurando por `0.5s`), melhorando muito a iteração de testes e a experiência de jogadores recorrentes.
6. **Análise de Performance & Garbage Collection (Etapa 7/8):**
   * **Ótima notícia sobre GC no código atual:** Nenhum dos métodos `Update()` ou `LateUpdate()` (`PlayerMovement`, `PlayerAnimator`, `ThirdPersonCamera`, `MenuButtonAnimator`) aloca memória gerenciada (0 bytes/frame de GC nos scripts autorais!). As únicas alocações de coroutines (`new WaitForSecondsRealtime`) ocorrem em transições pontuais da `00_Intro`.

---

## G. Pontos Inconclusivos (O Que Exige Teste em Play Mode ou Definição Externa)

Seguindo rigorosamente as Regras 2, 7 e 10, os itens abaixo **não foram presumidos** por dependerem de execução em Play Mode ou inspeção interna de binários de mídia:

1. **Duração real, bitrate efetivo e trilhas de áudio internas dos binários `PsStudio.mp4` e `Actv.mp4`:** Os `.meta` confirmam `enableTranscoding: 1` (`1920×1080`, H.264) e `importAudio: 1`, mas validar se o corte de `0.8s` de fade-in prejudica o impacto sonoro/visual do logo exige assistir à transição em Play Mode (ou consultar `clip.length` / `clip.audioTrackCount` em runtime).
2. **Sincronia visual Pé-Chão (*Foot Sliding*) e sensação de `sprintBobFrequency = 14`:** A coerência estética entre `moveSpeed = 5 m/s` (`walkAnimSpeed = 1.0`) e `sprintSpeed = 8.5 m/s` (`sprintAnimSpeed = 1.4`) com a passada real de `Ice_Running.anim` só pode ser julgada visualmente em Play Mode.
3. **Existência de `settings.json` prévio em `Application.persistentDataPath`:** Como esse diretório fica no perfil local do Windows fora do workspace, um `settings.json` antigo salvo em testes anteriores pode sobrescrever os padrões de `DefaultGameSettings.asset` durante o boot.

---

## H. Plano de Ação Priorizado

### Prioridade 1 — Bloqueadores Funcionais e Bugs de Alta Gravidade (Fazer Primeiro)
1. **Corrigir perda de foco de Teclado/Gamepad no `01_MainMenu`** (`m_DeselectOnBackgroundClick = 0` + guarda de recuperação de seleção + remoção dos `\n` extras em `JOGAR` e `CRÉDITOS`).
2. **Conectar `ThirdPersonCamera` ao `SettingsManager`** (`cameraSensitivity` como multiplicador sobre o ganho base `0.15f` + suporte real a `invertYAxis` + inscrição/desinscrição limpa em `OnSettingsApplied`).
3. **Limpar física e estrutura do `Player` em `PrototipoMove`** (desativar/remover os 13 `CapsuleCollider` estáticos dos ossos de `Hero_Ice`, ajustar pivô do `Player` para os pés, aplicar `Tag: Player` + Layer `Player`, trocar `MeshCollider` do `Floor` por `BoxCollider` e extrair `Player.prefab`).
4. **Habilitar `PrototipoMove.unity` no `EditorBuildSettings`** e conectar o fluxo real de botões em `MainMenuController` usando `UIPanel` (incluindo `Play → PrototipoMove` e `Quit`).

### Prioridade 2 — Desacoplamento de Input, Câmera 3D e Higiene de Projeto (Curto Prazo)
5. **Unificar Input via `InputSystem_Actions.inputactions` (`InputReader`)**, removendo `Keyboard.current`/`Mouse.current` hardcoded de `PlayerMovement` e `ThirdPersonCamera`, apontando os `EventSystem` para o mesmo asset e movendo o gerenciamento de cursor/`Escape` para fora da câmera.
6. **Ajustar câmera e renderização de `PrototipoMove.unity`** (`near clip = 0.1m` < `cameraRadius = 0.25m`, `far clip` coerente com cenário/fog/shadow distance, eliminar AA duplicado `4x MSAA + SMAA`, marcar cenário como `Static`, otimizar câmeras 2D de `00_Intro`/`01_MainMenu`).
7. **Corrigir animação de salto (`Ice_Jump` sem loop aéreo + *grounded grace timer*)** para evitar repetição no ar e falsos gatilhos em rampas.
8. **Higiene de Git e `_Core`** (adicionar `*.slnx` e `ProfilerCaptures/` ao `.gitignore`, completar `OnDestroy` em `GameCore`/`FrameRateManager` e consolidar acesso via `GameCore.Instance`).

### Prioridade 3 — Escalabilidade de Produção Indie/AAA (Médio Prazo)
9. **Extrair `MenuButton.prefab` + `ScriptableObjects` de configuração (`PlayerMovementConfig`, `CameraConfig`, `MenuButtonStyleConfig`)** e implementar os painéis reais de `OptionsPanel` (conectado ao `SettingsManager` + `MainAudioMixer`) e `CreditsPanel`.
10. **Adicionar `.asmdef` por domínio (`Core`, `Player`, `Camera`, `UI`)** e remover pacotes UPM de template não utilizados (`visualscripting`, `timeline`, `collab-proxy`, `multiplayer.center`).
