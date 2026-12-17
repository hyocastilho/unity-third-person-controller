# Fluxo de Commits, Versionamento (Tags) e Push — PrototipoMove

Este guia documenta o passo a passo padrão usado no projeto **PrototipoMove** para manter a *worktree* limpa, preservar a integridade dos arquivos `.meta` da Unity e versionar entregas com segurança.

---

## 1. Passo a Passo Completo (Do Código Limpo ao Push)

### Passo 1 — Conferir o estado da *worktree*
Antes de qualquer coisa, verifique o que foi modificado, adicionado ou removido:

```powershell
git status --short
```

- `M` = arquivo modificado
- `??` = arquivo novo (não rastreado)
- `D` = arquivo deletado

> **Regra de ouro na Unity:** sempre que criar, mover ou deletar um asset dentro de `Assets/`, o respectivo arquivo `.meta` precisa ir junto no commit. Nunca commite um asset sem o `.meta` dele.

### Passo 2 — Adicionar os arquivos na *Staging Area*
Você pode adicionar arquivos específicos ou tudo o que faz parte da entrega:

```powershell
# Exemplo adicionando pastas/arquivos específicos:
git add Assets/_Project/UI/Shared/Audio Assets/_Project/UI/Shared/Audio.meta

# Ou, se tudo no git status --short pertencer à mesma tarefa:
git add -A
```

### Passo 3 — Criar o Commit (Padrão Conventional Commits)
Escreva uma mensagem curta e clara indicando o tipo e o escopo da mudança:

- `feat(escopo): ...` — nova funcionalidade ou asset
- `fix(escopo): ...` — correção de bug ou ajuste
- `refactor(escopo): ...` — reorganização sem mudar comportamento
- `docs(escopo): ...` — documentação

```powershell
git commit -m "feat(ui-audio): integra UIAudioPlayer persistente no UIRoot (_Core)"
```

### Passo 4 — Criar a Tag de Versão (Versionamento)
Use **tags anotadas (`-a`)** para marcar marcos importantes do projeto:

```powershell
git tag -a v8 -m "v8: Sistema de audio 2D persistente de UI"
```

### Passo 5 — Enviar Commits e Tags para o GitHub (`git push`)
Envie a branch `main` junto com a nova tag:

```powershell
git push origin main v8
```

### Passo 6 — Confirmar que a *worktree* está 100% limpa
```powershell
git status
```
O resultado esperado é:
`nothing to commit, working tree clean`

---

## 2. Atualizar uma Versão Já Commitada: Manter `v8` ou Subir para `v8.1`?

Essa é uma dúvida muito comum. O Git **permite** apontar uma tag para outro commit, mas a escolha entre **reutilizar `v8`** ou **criar `v8.1`** depende de **onde a tag está**:

### Cenário A — Você ainda NÃO deu `git push` (a tag só existe no seu PC)
Se você acabou de commitar e criar `v8` localmente, percebeu um erro, fez um novo commit de correção (`fix(...)`) e ainda não enviou para o GitHub:

- **Pode manter `v8` sem problemas.** Basta mover a tag localmente com `-f` (*force*):
  ```powershell
  git tag -f -a v8 -m "v8: Sistema de audio 2D persistente de UI (com fade-out ajustado)"
  git push origin main v8
  ```

### Cenário B — Você JÁ deu `git push` da tag `v8` para o GitHub
Se `v8` já foi enviada para o `origin` (GitHub):

- **O Git NÃO aceita dois commits diferentes com a mesma tag no `push` normal.** Se você tentar `git push origin v8` depois de mover a tag localmente, o GitHub vai rejeitar (`rejected - already exists`).
- **Padrão profissional (SemVer / Estúdios Indie e AAA):** **crie uma nova tag de incremento (`v8.1`)** para o novo commit de correção:
  ```powershell
  # 1. Faça o commit da correção
  git add -A
  git commit -m "fix(ui-audio): ajusta volume do hover no MainMenu"

  # 2. Crie a versão 8.1
  git tag -a v8.1 -m "v8.1: Ajuste fino de volume no hover da UI"

  # 3. Envie normalmente sem precisar forçar nada
  git push origin main v8.1
  ```
- **Por que `v8.1` é mais seguro que forçar `v8`?**
  - Mantém o histórico imutável e rastreável (`v8` = entrega original, `v8.1` = correção pontual, `v9` = próxima feature grande).
  - Evita conflito de cache caso você ou outro membro/máquina já tenha baixado a `v8` antiga.

*(Obs.: se você realmente precisar sobrescrever uma tag já enviada ao GitHub em um caso excepcional, o comando é `git push --force origin refs/tags/v8`, mas evite isso no dia a dia em favor de `v8.1`.)*
