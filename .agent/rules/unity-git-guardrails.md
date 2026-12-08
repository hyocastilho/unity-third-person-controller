---
trigger: always_on
---

# Regras Inegociáveis — Projeto PrototipoMove (Unity 6 URP)

## 1. Trava Obrigatória de Git (Inviolável)
- ANTES de criar, editar, mover ou deletar qualquer arquivo (.cs, .unity, .prefab, .asset, ProjectSettings) ou executar qualquer ferramenta de escrita via Unity MCP, execute `git status --short`.
- Se existir qualquer alteração não commitada (working tree suja), PARE imediatamente, liste os arquivos pendentes e exija que o usuário faça um commit de checkpoint antes de prosseguir.
- Nunca execute comandos destrutivos de Git (`git reset --hard`, `git clean -fd`, `git checkout -- .`) sem autorização explícita do usuário.
- Nunca delete ou mova arquivos sem preservar/atualizar seus respectivos `.meta` (`Visible Meta Files`).

## 2. Modo Diagnóstico Primeiro (Preservar Curva de Aprendizado)
- Priorize leitura e auditoria (Hierarchy, Inspector, Console, scripts).
- Não modifique cenas (`.unity`), prefabs (`.prefab`) ou arquitetura de código de forma autônoma: explique primeiro o diagnóstico, proponha a mudança e aguarde aprovação explícita antes de aplicar.
- Quando autorizado a alterar algo na cena ou prefab via MCP, liste exatamente quais GameObjects, componentes e campos foram alterados.

## 3. Padrões Arquiteturais do PrototipoMove
- Respeite os namespaces: `PrototipoMove.Core`, `PrototipoMove.UI`, `PrototipoMove.UI.Intro`, `PrototipoMove.UI.MainMenu`.
- O `_Core` é inicializado exclusivamente via `CoreBootstrapper` (`BeforeSceneLoad`) a partir de `Assets/_Project/Core/Resources/_Core.prefab`. Nunca adicione `_Core` manualmente nas cenas.
- Na cena `00_Intro`, não altere `VideoAudioOutputMode.Direct`, `Skip On Drop` ou `Transcode` dos clipes sem confirmação explícita.