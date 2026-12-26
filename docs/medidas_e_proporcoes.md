# Medidas, Proporções e Padrões de Level Design — PrototipoMove

Este documento registra a auditoria de dimensões reais (extraídas diretamente das malhas, prefabs, colisores e cena no Unity Editor), a unidade base do projeto e os ajustes aplicados para padronizar a escala de personagens, montaria, props, arquitetura e câmera em 3ª pessoa.

---

## 1. Unidade Base do Projeto

- **Engine:** Unity 6 (`6000.7.1f1`, URP `17.7.0`)
- **Unidade Base:** **`1 unidade Unity = 1 metro (1:1)`**
- **Fator de Conversão:** `1,0` (todos os valores em metros são aplicados diretamente em unidades Unity).
- **Observação sobre FBXs importados:** Modelos exportados em centímetros (`Knight.fbx`, `SM_Medieval_Chest.fbx`, `SM_EN_Sewers.fbx`) usam `fileScale = 0.01` no `ModelImporter` ou fator hierárquico interno (`SM_Horse_Arabian.fbx`), já normalizados pelo Unity para o espaço de mundo em metros.

---

## 2. Arquivos Mapeados no Projeto

| Categoria | Prefab / Config / Script | Modelo FBX | Instância na Cena (`PrototipoMove.unity`) |
| :--- | :--- | :--- | :--- |
| **Cavaleiro (Personagem)** | `Assets/_Project/Player/Prefabs/Player.prefab`<br>`Assets/_Project/Player/Configs/DefaultPlayerMovementConfig.asset`<br>`Assets/_Project/Player/Scripts/PlayerMovement.cs` | `Assets/_Project/Player/Models/Knight.fbx` (ativo na cena)<br>`Assets/_Project/Player/Models/SM_Player_Knight.fbx` (no prefab) | `Player` (`Player/Knight` ativo; `Player/Player_Knight_Visual` inativo) |
| **Cavalo Árabe** | `Assets/_Project/Mounts/Horse/Prefabs/PF_Horse_Arabian.prefab` | `Assets/_Project/Mounts/Horse/Models/SM_Horse_Arabian.fbx` | `Environment/HorseTetherStation/PF_Horse_Arabian` |
| **Baú** | *(instância direta do FBX na cena)* | `Assets/_Project/Interactables/Chest/Models/SM_Medieval_Chest.fbx` | `Medieval_Chest` |
| **Escada** | `Assets/_Project/Environment/Architecture/Stairs/Prefabs/PF_Medieval_Stairs.prefab` | `Assets/_Project/Environment/Architecture/Stairs/Models/SM_Medieval_Stairs_4x1p5.fbx` | `Environment/Level_Circuit/Medieval_Stairs` |
| **Corredor** | `Assets/_Project/Environment/Architecture/Walls/Prefabs/PF_Ruin_Wall_6x4.prefab` | `Assets/_Project/Environment/Architecture/Walls/Models/SM_Ruin_Wall_6x4.fbx`<br>`Assets/_Project/Environment/Architecture/SewerWalls/Models/SM_EN_Sewers.fbx` *(arco de entrada)* | `Environment/Level_Circuit/Ruin_Wall_Corridor_L`<br>`Environment/Level_Circuit/Ruin_Wall_Corridor_R`<br>`Environment/Level_Circuit/Ruin_Wall_Corridor_Ceiling`<br>`SM_EN_Sewers/Arch_Door_01` *(obs. abaixo)* |
| **Wall (Paredes)** | `Assets/_Project/Environment/Architecture/Walls/Prefabs/PF_Ruin_Wall_6x4.prefab` | `Assets/_Project/Environment/Architecture/Walls/Models/SM_Ruin_Wall_6x4.fbx` | `Ruin_Wall_Corridor_L/R/Ceiling` |
| **Barrier (Barreiras)** | `Assets/_Project/Environment/Architecture/Barriers/Prefabs/PF_Ruin_Barrier_4x1.prefab` | `Assets/_Project/Environment/Architecture/Barriers/Models/SM_Ruin_Barrier_4x1.fbx` | `Ruin_Barrier_Jump_01`, `Jump_02`, `Jump_03`, `Ruin_Barrier_Backstop` |
| **Câmera** | `Assets/_Project/Camera/Configs/DefaultThirdPersonCameraConfig.asset`<br>`Assets/_Project/Camera/Prefabs/GameplayCamera.prefab`<br>`Assets/_Project/Camera/Scripts/ThirdPersonCamera.cs`<br>`Assets/_Project/Camera/Scripts/ThirdPersonCameraConfig.cs` | — | `Main Camera` |

---

## 3. Tabela Comparativa — Dimensões Atuais vs. Novas Medidas Aplicadas (em Metros / Graus)

### 3.1 Escala Real (1:1) — Seres Vivos e Props de Referência

| Elemento | Parâmetro | Regra / Alvo | Antes (Medido) | Depois (Aplicado) | Status |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Cavaleiro (Personagem)** | Altura visual (`Knight` ativo) | `1,85 m` | `1,900 m` (`scale 1.0`) | **`1,850 m`** (`scale 0.9737`) | Ajustado |
| **Cavaleiro (Prefab Visual)** | Altura visual (`Player_Knight_Visual`) | `1,85 m` | `1,878 m` (`scale 1.0`) | **`1,850 m`** (`scale 0.9851`) | Ajustado |
| **Cavaleiro (Olhos)** | Linha dos olhos / câmera ombro | `1,70 m` | Osso `Head` em `1,66 m` (olhos `~1,74 m`); `shoulderOffset.y = 1,80 m` | Osso `Head` em `1,62 m` (olhos **`~1,70 m`**); `shoulderOffset.y = 1,70 m` | Ajustado |
| **Cavaleiro (Colisor)** | `CharacterController` Altura / Centro | Altura `1,85 m` | `height = 2,00 m`, `center.y = 1,00 m` | **`height = 1,85 m`**, **`center.y = 0,925 m`** | Ajustado |
| **Cavaleiro (Colisor)** | `CharacterController` Diâmetro (`2 × radius`) | `0,70 m – 0,80 m` | `radius = 0,35 m` (`Ø 0,70 m`) | **`radius = 0,38 m`** (**`Ø 0,76 m`**) | Ajustado |
| **Cavalo Árabe** | Altura na cernelha (ombro) | `1,50 m` | `~2,22 m` (`Model scale 1.0`) | **`~1,50 m`** (`Model scale 0.675`) | Ajustado |
| **Cavalo Árabe** | Altura total (topo da cabeça) | `1,70 m – 1,80 m` | Crânio `2,65 m` (orelhas `2,75 m`) | Crânio **`1,79 m`** (orelhas `1,86 m`) | Ajustado |
| **Cavalo Árabe** | Comprimento total | `2,20 m – 2,40 m` | Corpo `3,26 m` (c/ cauda `3,46 m`) | Corpo **`2,20 m`** (c/ cauda **`2,33 m`**) | Ajustado |
| **Cavalo Árabe (Colisor)** | `CapsuleCollider` (eixo Z) | Proporcional à malha | `r = 0,56 m`, `h = 2,89 m`, `center = (0, 1.48, 0)` | **`r = 0,38 m`**, **`h = 2,10 m`**, **`center = (0, 0.98, 0.05)`** | Ajustado |
| **Baú (`Medieval_Chest`)** | Altura (Y) | `0,55 m – 0,65 m` | `0,830 m` (`scale 1.0`, `pos.y = 0,422`) | **`0,600 m`** (`scaleY = 0.7229`, `pos.y = 0,300`) | Ajustado |
| **Baú (`Medieval_Chest`)** | Largura (X) | `0,90 m – 1,10 m` | `1,169 m` | **`1,000 m`** (`scaleX = 0.8554`) | Ajustado |
| **Baú (`Medieval_Chest`)** | Profundidade (Z) | `0,55 m` | `0,823 m` | **`0,550 m`** (`scaleZ = 0.6683`) | Ajustado |
| **Baú (Colisor)** | `BoxCollider` (mundo) | Alinhado à malha | `1,00 × 1,00 × 1,00 m` (desalinhado) | **`1,000 × 0,600 × 0,550 m`** (local `1.169 × 0.8303 × 0.8228`) | Ajustado |
| **Poste (`PF_Hitching_Post`)** | Altura × Largura × Profundidade / Argola | Semirrealista proporcional ao cavalo (`1,50 m` cernelha) | `1,33 × 0,76 × 0,48 m` (*stylized*); argola `Y = 0,95 m` | **`1,17 × 0,65 × 0,37 m`** (semirrealista 2K PBR); argola **`Y = 0,90 m`** (`localZ = -0,140`) | Remodelado |
| **Corda (`PF_Tether_Rope`)** | Rig / Repouso / Física | Encaixe exato + física de indústria | 9 ossos; ponta em `Y = 1,959 m` (flutuando); interp. linear | **13 ossos** (`Rope_Seg_00..12`); repouso exato `Y = 0,900 → 1,335 m` (`0,000 m` no poste, `0,008 m` na cabeçada); solver **Verlet / PBD** zero-GC | Remodelado |

### 3.2 Escala Arquitetônica Ampliada (+25% a +35% para 3ª Pessoa e Combate)

| Elemento | Parâmetro | Regra / Alvo | Antes (Medido) | Depois (Aplicado) | Status |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Corredor (`Ruin_Wall_Corridor`)** | Largura interna livre | `2,50 – 3,00 m` (`>= 3,50 m` p/ cavalo) | **`4,00 m`** (`X = -2,00` a `+2,00`) | **`4,00 m`** (mantido) | Já conforme |
| **Corredor (`Ruin_Wall_Corridor`)** | Pé-direito livre | `3,50 m – 4,00 m` | **`3,50 m`** (face inferior do teto) | **`3,50 m`** (mantido) | Já conforme |
| **Wall (`PF_Ruin_Wall_6x4`)** | Pé-direito (altura) | `3,50 m – 4,00 m` | **`3,99 m`** visual / **`4,00 m`** colisor | **`3,99 m`** visual / **`4,00 m`** colisor (mantido) | Já conforme |
| **Barrier — Salto / Cintura (`Jump_01/02/03`)** | Altura (Y) | `1,10 m` | `0,991 m` visual / `1,00 m` colisor (`pos.y = 0,50`) | **`1,100 m`** visual e colisor (`scaleY = 1.11`, `pos.y = 0,55`) | Ajustado |
| **Barrier — Bloqueio Total (`Backstop`)** | Altura (Y) | `1,80 m – 2,00 m` | `0,991 m` visual / `1,00 m` colisor (`pos.y = 0,50`) | **`1,900 m`** visual e colisor (`scaleY = 1.9173`, `pos.y = 0,95`) | Ajustado |
| **Escada (`PF_Medieval_Stairs`)** | Altura do degrau (espelho) | `0,20 m – 0,25 m` | **`0,250 m`** (6 subidas até `1,50 m`) | **`0,250 m`** (preserva encaixe com a ponte em `Y = 1,50 m`) | Conforme |
| **Escada (`PF_Medieval_Stairs`)** | Profundidade do degrau (pisada) | `0,35 m – 0,40 m` | `0,462 m` (passo `0,500 m`) | **`0,370 m`** (passo `0,400 m`, `Visual.scaleZ = 0.80`) | Ajustado |
| **Escada (Colisor)** | Rampa invisível suavizada | Rampa suave sem tremor | `Stairs_Ramp_Collider` a `-30,96°` (`sizeZ = 2,915 m`) | **`Stairs_Ramp_Collider` a `-36,87°`** (`sizeZ = 2,50 m`, `lPos = (0, 0.63, 1.09)`, root sem cisalhamento); `Stairs_Landing_Collider` (`sizeZ = 1,20 m`, `centerZ = 2,60 m`); cena `pos.z: 7,00 → 7,80` | Ajustado |

### 3.3 Câmera de 3ª Pessoa (Cinemachine 3 — Estética Medieval AAA)

| Elemento | Parâmetro | Regra / Alvo | Antes (Script Próprio) | Depois (Cinemachine 3) | Status |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Câmera (`CM_ThirdPerson_Exploration`)** | Field of View (FOV base / sprint / ombro) | `50° – 60°` cinematográfico | `70°` (`+5°` sprint = `75°`) | **`54°`** base / **`60°`** sprint / **`48°`** ombro | Migrado |
| **Órbita (`CinemachineOrbitalFollow`)** | Estilo e Raio (Center Rig) | `ThreeRing` `3,00 – 3,60 m` | `3,20 m` fixo (`z = -3,20`) | **`3,35 m`** (`RadialAxis 1.0 → 1.15` sprint / `0.78` ombro) | Migrado |
| **Pivô (`Player/CameraPivot`)** | Altura do pivô de tracking | Peito superior / ombro (`~1,58 m`) | `y = 1,90 m` | **`1,58 m`** + Center Height `+0,20 m` (`~1,78 m` efetivo) | Migrado |
| **Composição (`CinemachineRotationComposer`)** | Enquadramento sobre o ombro | Regra dos Terços em Screen Space | `x = 0` (tpc) / `0.65` (ombro) | **`ScreenPosition (-0.10, 0.04)`** exploração / **`(-0.22, 0.02)`** ombro | Migrado |
| **Colisão (`CinemachineDeoccluder`)** | Proteção anti-clipping | Layer 6 (`Environment`) | SphereCast manual | **`CameraRadius = 0.30 m`**, `DampingWhenOccluded = 0.05`, `Damping = 0.55` | Migrado |

---

## 4. Decisões Técnicas e Cuidados de Engenharia

1. **Rampa da Escada sem Cisalhamento no PhysX (`PF_Medieval_Stairs.prefab`):**
   - Aplicar escala não-uniforme (`scaleZ = 0.80`) diretamente no pai de um `BoxCollider` rotacionado (`Stairs_Ramp_Collider`) gera cisalhamento (*shear*) no PhysX.
   - Solução adotada: separar a malha visual em um filho `Visual` (`localScale = (1, 1, 0.80)`) mantendo o root `PF_Medieval_Stairs` em `(1, 1, 1)` e recalculando `Stairs_Ramp_Collider` com ângulo exato de `atan(1.50 / 2.00) = 36,87°` (confortavelmente abaixo do `slopeLimit = 45°` do `CharacterController`).
   - Na cena, `Medieval_Stairs` foi deslocada em Z de `7,00` para `7,80` para que o patamar (`Z_max = 11,00`) continue encaixado sem fenda na `Medieval_Bridge`.

2. **Cavalo e Estação de Amarração (`HorseTetherStation`):**
   - A escala uniforme `0,675` foi aplicada no filho `Model` de `PF_Horse_Arabian.prefab` para manter o root em `(1, 1, 1)` com `CapsuleCollider` expresso diretamente em metros reais e escalar proporcionalmente todos os ossos, animações e o `RopeAttachAnchor`.
   - Na cena, `PF_Horse_Arabian.localPosition.z` foi ajustado de `-2,62` para `-2,12` para preservar a mesma distância horizontal natural (`~0,94 m`) entre o focinho/cabeçada (`RopeAttachAnchor`) e a argola do poste (`PF_Hitching_Post/RopeRingAnchor`), evitando esticamento artificial da corda controlada pelo `TetherRopeController`.

3. **Barreiras de Salto vs. Física do Player:**
   - Com `DefaultPlayerMovementConfig.jumpHeight = 1,20 m` e `CharacterController.stepOffset = 0,30 m`, as barreiras de salto elevadas para `1,10 m` permanecem totalmente transponíveis no pulo.
   - `Ruin_Barrier_Backstop` (limite traseiro em `Z = -21,00`) recebeu altura de bloqueio de corpo inteiro (`1,90 m`).

4. **Observação de Level Design — Arco `SM_EN_Sewers/Arch_Door_01`:**
   - Na cena `PrototipoMove.unity`, existe uma instância solta na raiz de `SM_EN_Sewers.fbx` contendo `Arch_Door_01` posicionado na entrada do corredor (`pos = (0.07, 0, -0.97)`) e `Cube_01` ao lado (`pos = (-5.27, 2.70, 0.90)`), ambos na layer `Default` e sem colisores.
   - A abertura interna de `Arch_Door_01` mede atualmente **`1,94 m` de largura × `2,45 m` de altura**, mais estreita que o corredor de **`4,00 m × 3,50 m`** logo atrás dele. Ele não foi alterado automaticamente por parecer um asset em teste fora de `Environment`; caso seja mantido como portal definitivo do corredor, recomenda-se centralizá-lo em `X = 0`, movê-lo para `Environment/Level_Circuit`, adicionar colisores nos pilares/topo e escalá-lo para comportar passagem montada (`largura livre >= 3,50 m`, `altura livre >= 3,50 m`).

---

## 5. Referências Técnicas

- **Unity 6 Manual — Character Controller:** definição de `Height`, `Radius`, `Center`, `Slope Limit`, `Step Offset` e `Skin Width` em metros (`1 unit = 1 meter`).
- **Unity 6 Manual — Colliders & Transform Scale:** boas práticas para evitar escala não-uniforme sobre colisores rotacionados no PhysX.
- **Unity 6 Scripting API — `Camera.fieldOfView` e `Physics.SphereCast`:** base para enquadramento e proteção anti-clipping em câmeras de 3ª pessoa.
