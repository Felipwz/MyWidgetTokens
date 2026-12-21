# Team Install Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the pill a single `.exe` any teammate can double-click on any Windows + WSL machine: it installs itself, extracts the embedded collector, and runs it without hardcoded user, distro or repo paths.

**Architecture:** The collector `.py` files are embedded in `MyWidgetTokens.exe`. At startup the pill copies itself into `%LOCALAPPDATA%\MyWidgetTokens\app\` (first run or update), extracts the collector into `%LOCALAPPDATA%\MyWidgetTokens\collector\`, and starts it with `wsl.exe --cd <windows dir> --exec python3 -B main.py`, passing the status path through `WSLENV`. Pure decisions live in `Pill.Core` (tested on Linux). `Pill.App` only wires them to the OS.

**Tech Stack:** Python 3.10+ stdlib (collector, `unittest`); .NET 10 (`Pill.Core` net10.0 + xUnit; `Pill.App` net10.0-windows WPF).

**Spec:** `docs/superpowers/specs/2026-12-20-team-install-design.md`. It amends `docs/superpowers/specs/2026-12-18-token-usage-pill-design.md`.

## Global Constraints

- **Branch:** `feat/team-install` (already created from `origin/feat/pill`). Never push to `feat/pill`.
- **Prerequisite for pill tests:** `sudo apt-get install -y dotnet-sdk-10.0` (not installed on this machine yet).
- **Supported environment:** Windows 11 + WSL2, default distro, Claude Code logged in **inside** WSL with an OAuth subscription account.
- **Collector:** Python `>= 3.10`, stdlib only.
- **Collector network:** only `https://api.anthropic.com/api/oauth/usage`. No new network calls anywhere.
- **Secrets:** the token never reaches `status.json`, logs or exception text. `collector/tests/test_no_token_leak.py` must keep passing.
- **No hardcoded paths:** after this plan, `rtk proxy grep -rn "lfsouza\|ProjetosPessoais\|Ubuntu-24.04" collector pill --include='*.py' --include='*.cs' --include='*.sh'` returns nothing.
- **Status path env:** `MWT_STATUS_PATH`, passed with `WSLENV` flag `/p`.
- **User-facing copy:** Portuguese. Code, comments and commits in English.
- **Commit messages:** end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. **Windows user name with spaces** (`C:\Users\Luiz Felipe\...`): the `--cd` directory must stay one argument. → test in Task 2.
2. **Teammate already has `WSLENV` set** (e.g. `USERPROFILE/p`): we must append, not clobber. → test in Task 2.
3. **Old `pill.json` with `distro`/`collectorPath` keys:** it must load with no error, and the keys are dropped on the next save. → test in Task 2.
4. **The installed copy relaunching itself** (same path, different letter case, e.g. `c:\users\...` vs `C:\Users\...`): must not reinstall in a loop. → test in Task 4.
5. **Old `status.json` still holding `antigravity` after `agy` is gone:** it stays visible as stale data, not "sem dados". → test in Task 3.

---

### Task 1: Collector: required status path, Python floor, optional Antigravity

**Files:**
- Modify: `collector/main.py` (remove `DEFAULT_STATUS_PATH`; edit `build_providers`, `main`, add version check)
- Modify: `collector/README.md`
- Test: `collector/tests/test_main.py`

**Interfaces:**
- Produces: `main.main(argv) -> int` returns `2` when `MWT_STATUS_PATH` is unset or empty, without creating any directory. `main.build_providers() -> list[Provider]` includes `antigravity` only when `antigravity.find_agy()` is not `None`.

- [ ] **Step 1: Write failing tests** in `collector/tests/test_main.py`

```python
class BuildProvidersTest(unittest.TestCase):
    def test_antigravity_only_when_agy_found(self):
        with mock.patch("main.antigravity.find_agy", return_value=None):
            self.assertEqual([p.name for p in main.build_providers()], ["claude"])
        with mock.patch("main.antigravity.find_agy", return_value="/usr/bin/agy"):
            self.assertEqual([p.name for p in main.build_providers()], ["claude", "antigravity"])

class StatusPathRequiredTest(unittest.TestCase):
    def test_missing_env_returns_2_and_writes_nothing(self):
        env = {k: v for k, v in os.environ.items() if k != "MWT_STATUS_PATH"}
        with mock.patch.dict(os.environ, env, clear=True), \
             mock.patch("main.build_providers") as build:
            self.assertEqual(main.main(["--once"]), 2)
            build.assert_not_called()

    def test_empty_env_returns_2(self):
        with mock.patch.dict(os.environ, {"MWT_STATUS_PATH": ""}):
            self.assertEqual(main.main(["--once"]), 2)
```

- [ ] **Step 2: Run and verify they fail**

Run: `python3 -m unittest discover -s collector/tests -t collector -v 2>&1 | tail -5`
Expected: FAIL. `build_providers` still returns both providers, and `main` falls back to the `lfsouza` path.

- [ ] **Step 3: Implement**

In `collector/main.py`:
- Delete `DEFAULT_STATUS_PATH`.
- At the start of `main`, read `os.environ.get("MWT_STATUS_PATH")`. If it is falsy, call `log("MWT_STATUS_PATH not set")` and `return 2`. This must happen before `mkdir` and before `build_providers()`.
- In `build_providers`, append `antigravity` only if `antigravity.find_agy()` is truthy.
- Right after `import sys` and before the local imports (`from model import ...`), add:
  `if sys.version_info < (3, 10): sys.exit("MyWidgetTokens collector needs Python >= 3.10")`

- [ ] **Step 4: Run the whole collector suite**

Run: `python3 -m unittest discover -s collector/tests -t collector -v 2>&1 | tail -3`
Expected: `OK`. Any existing test that relied on the default path must set `MWT_STATUS_PATH`; they already do (`test_main.py` lines 82, 128, 144, 160, 189, 321).

- [ ] **Step 5: Update `collector/README.md`** "Rodar" section:

```
    MWT_STATUS_PATH=/tmp/mwt/status.json python3 collector/main.py --once
```

Sem `MWT_STATUS_PATH` o coletor sai com código 2. A pílula define a variável sozinha. O Antigravity só é consultado se `agy` existir.

- [ ] **Step 6: Commit**

```bash
rtk git add collector/main.py collector/tests/test_main.py collector/README.md
rtk git commit -m "feat(collector): require MWT_STATUS_PATH, enforce Python 3.10, make Antigravity optional"
```

---

### Task 2: Core: settings without paths, collector command and environment

**Files:**
- Modify: `pill/Pill.Core/PillSettings.cs` (remove `Distro`, `CollectorPath` and their `Sanitize` lines 100–101)
- Modify: `pill/Pill.Core/CollectorCommand.cs`
- Modify: `pill/Pill.Core/AppPaths.cs`
- Test: `pill/Pill.Core.Tests/SettingsStoreTests.cs`, `pill/Pill.Core.Tests/ProcessPartsTests.cs`

**Interfaces:**
- Produces:
  - `AppPaths.AppDir` → `Path.Combine(Root, "app")`
  - `AppPaths.CollectorDir` → `Path.Combine(Root, "collector")`
  - `CollectorCommand.Arguments(string collectorDir) -> IReadOnlyList<string>`
  - `CollectorCommand.Environment(string statusFile, string? existingWslEnv) -> IReadOnlyDictionary<string, string>`
  - `CollectorCommand.FileName` stays `"wsl.exe"`.

- [ ] **Step 0: Install the SDK** if it is missing: `sudo apt-get install -y dotnet-sdk-10.0`, then `dotnet --version` shows `10.`.

- [ ] **Step 1: Write failing tests**
  - **`SettingsStoreTests`:** remove the `Distro`/`CollectorPath` asserts at lines 26–27 and 110–111. Add:

```csharp
[Fact]
public void Legacy_distro_and_collector_path_keys_are_ignored_and_dropped_on_save()
{
    Directory.CreateDirectory(_dir);
    File.WriteAllText(FilePath, """{"opacity": 0.6, "distro": "Ubuntu-24.04", "collectorPath": "/old/main.py"}""");

    var s = SettingsStore.Load(FilePath);
    SettingsStore.Save(FilePath, s);

    Assert.Equal(0.6, s.Opacity);
    var text = File.ReadAllText(FilePath);
    Assert.DoesNotContain("distro", text);
    Assert.DoesNotContain("collectorPath", text);
}
```

  - **`CollectorCommandTests`:** replace both tests with:

```csharp
[Fact]
public void Runs_main_py_from_collector_dir_on_default_distro()
{
    Assert.Equal(
        new[] { "--cd", @"C:\Users\Luiz Felipe\AppData\Local\MyWidgetTokens\collector",
                "--exec", "python3", "-B", "main.py", "--exit-on-stdin-eof" },
        CollectorCommand.Arguments(@"C:\Users\Luiz Felipe\AppData\Local\MyWidgetTokens\collector"));
}

[Theory]
[InlineData(null, "MWT_STATUS_PATH/p")]
[InlineData("", "MWT_STATUS_PATH/p")]
[InlineData("USERPROFILE/p", "USERPROFILE/p:MWT_STATUS_PATH/p")]
public void Environment_passes_status_path_and_keeps_existing_wslenv(string? existing, string expectedWslEnv)
{
    var env = CollectorCommand.Environment(@"C:\x\status.json", existing);

    Assert.Equal(@"C:\x\status.json", env["MWT_STATUS_PATH"]);
    Assert.Equal(expectedWslEnv, env["WSLENV"]);
}
```

  - **`AppPathsTests.Files_live_in_root`:** add asserts for `AppDir` (`Path.Combine(_root, "app")`) and `CollectorDir` (`Path.Combine(_root, "collector")`).

- [ ] **Step 2: Run and verify they fail**

Run: `dotnet test pill/Pill.Core.Tests 2>&1 | tail -5`
Expected: build errors. `Arguments(string)`, `Environment`, `AppDir` and `CollectorDir` do not exist yet.

- [ ] **Step 3: Implement** the signatures from the Interfaces block. `Arguments` takes no distro and emits no `-d`.

- [ ] **Step 4: Run tests**

Run: `dotnet test pill/Pill.Core.Tests 2>&1 | tail -3`
Expected: `Passed!`. `Pill.App` will not compile until Task 5. That is expected; this step runs only the Core tests.

- [ ] **Step 5: Commit**

```bash
rtk git add pill/Pill.Core pill/Pill.Core.Tests
rtk git commit -m "feat(pill-core): drop distro/collector path settings; build wsl --cd command and WSLENV"
```

---

### Task 3: Core: show only present providers; one-line collector diagnostics

**Files:**
- Modify: `pill/Pill.Core/PillPresenter.cs`
- Modify: `pill/Pill.Core/ErrorText.cs`
- Create: `pill/Pill.Core/CollectorFailure.cs`
- Test: `pill/Pill.Core.Tests/PillPresenterTests.cs`, `pill/Pill.Core.Tests/ErrorTextTests.cs`, `pill/Pill.Core.Tests/ProcessPartsTests.cs`

**Interfaces:**
- Produces:
  - `CollectorFailure.WslMissing = "wsl_missing"`
  - `CollectorFailure.CollectorFailed = "collector_failed"`
  - `CollectorFailure.QuickExit = TimeSpan.FromSeconds(10)`
  - `CollectorFailure.AfterExit(TimeSpan ranFor, bool statusFileExists) -> string?` returns `CollectorFailed` when `ranFor < QuickExit && !statusFileExists`, else `null`.
  - `PillPresenter.Build(StatusSnapshot? snap, bool fileFresh, DateTimeOffset now, Thresholds t, string? collectorFailure = null)`:
    - `claude` is always present;
    - every other key in `ProviderOrder` appears only if `snap?.Providers` contains it;
    - when a provider has no status entry and `collectorFailure` is not null, its view's `Error` is `collectorFailure` instead of `ProviderEvaluator.NoData`.

- [ ] **Step 1: Write failing tests**
  - **`PillPresenterTests`:**
    - Rename `Builds_both_providers_in_fixed_order` to `Builds_present_providers_in_fixed_order`. Its asserts stay the same, because `TestData.StatusJson` has both providers.
    - `No_snapshot_means_no_data_for_everyone` becomes:

      ```csharp
      var views = PillPresenter.Build(null, false, Now, Thresholds.Default);
      Assert.Equal(new[] { "claude" }, views.Select(v => v.Key));
      Assert.Equal(ProviderEvaluator.NoData, views[0].Error);
      ```

    - `Missing_provider_entry_is_no_data` becomes `Absent_optional_provider_is_hidden`, asserting `views.Select(v => v.Key)` equals `["claude"]`.
    - Add (Review Focus 5):

      ```csharp
      [Fact]
      public void Old_antigravity_entry_stays_visible_as_stale()
      {
          var views = PillPresenter.Build(StatusReader.Parse(TestData.StatusJson), true,
              TestData.FetchedAt.AddHours(2), Thresholds.Default);
          Assert.Equal(ProviderState.Stale, views.Single(v => v.Key == "antigravity").State);
      }

      [Fact]
      public void Collector_failure_replaces_no_data_text()
      {
          var views = PillPresenter.Build(null, false, Now, Thresholds.Default, CollectorFailure.WslMissing);
          Assert.Equal("wsl_missing", views[0].Error);
      }
      ```

  - **`ErrorTextTests`:** add two `InlineData` rows:
    - `("claude", "wsl_missing", "WSL não instalado")`
    - `("claude", "collector_failed", "coletor não iniciou: confira python3 --version (≥ 3.10) no WSL")`
  - **`ProcessPartsTests`:** add `CollectorFailureTests` with the four combinations:
    - `(3s, false)` → `collector_failed`
    - `(3s, true)` → `null`
    - `(30s, false)` → `null`
    - `(30s, true)` → `null`

- [ ] **Step 2: Run and verify they fail**

Run: `dotnet test pill/Pill.Core.Tests 2>&1 | tail -5`
Expected: build error. `CollectorFailure` and the new `Build` parameter do not exist yet.

- [ ] **Step 3: Implement** per the Interfaces block. The two new `ErrorText` arms go above the `NoData` arm, using the exact strings from Step 1.

- [ ] **Step 4: Run tests**

Run: `dotnet test pill/Pill.Core.Tests 2>&1 | tail -3`
Expected: `Passed!`.

- [ ] **Step 5: Commit**

```bash
rtk git add pill/Pill.Core pill/Pill.Core.Tests
rtk git commit -m "feat(pill-core): hide absent optional providers; one-line WSL/collector diagnostics"
```

---

### Task 4: Core: embedded collector extraction and install decision

**Files:**
- Create: `pill/Pill.Core/CollectorFiles.cs`
- Create: `pill/Pill.Core/SelfInstall.cs`
- Modify: `pill/Pill.Core.Tests/Pill.Core.Tests.csproj` (embed two fixture files)
- Create: `pill/Pill.Core.Tests/Fixtures/collector/main.py`, `pill/Pill.Core.Tests/Fixtures/collector/providers/x.py` (one-line content each)
- Test: `pill/Pill.Core.Tests/SelfInstallTests.cs` (both test classes live here)

**Interfaces:**
- Produces:
  - `CollectorFiles.ResourcePrefix = "collector/"`
  - `CollectorFiles.Extract(System.Reflection.Assembly asm, string destDir) -> int`:
    - writes every manifest resource whose name, with `\` normalized to `/`, starts with `ResourcePrefix`;
    - the target is `destDir/<rest of name>`, creating subfolders and overwriting existing files;
    - returns the count of files written.
  - `SelfInstall.NeedsInstall(string exePath, string appDir) -> bool`: true when `Path.GetDirectoryName(Path.GetFullPath(exePath))` differs from `Path.GetFullPath(appDir)` (trailing separator trimmed), compared with `StringComparison.OrdinalIgnoreCase`.

- [ ] **Step 1: Embed fixtures** in `Pill.Core.Tests.csproj`:

```xml
<ItemGroup>
  <EmbeddedResource Include="Fixtures\collector\**\*.py"
                    LogicalName="collector/%(RecursiveDir)%(Filename)%(Extension)" />
</ItemGroup>
```

- [ ] **Step 2: Write failing tests**

```csharp
public sealed class CollectorFilesTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void Extracts_embedded_collector_tree_and_overwrites()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "main.py"), "stale");

        var n = CollectorFiles.Extract(typeof(CollectorFilesTests).Assembly, _dir);

        Assert.Equal(2, n);
        Assert.NotEqual("stale", File.ReadAllText(Path.Combine(_dir, "main.py")));
        Assert.True(File.Exists(Path.Combine(_dir, "providers", "x.py")));
    }
}

public class SelfInstallTests
{
    [Theory]
    [InlineData("/home/u/Downloads/MyWidgetTokens.exe", "/home/u/app", true)]
    [InlineData("/home/u/app/MyWidgetTokens.exe", "/home/u/app", false)]
    [InlineData("/home/u/app/MyWidgetTokens.exe", "/home/u/app/", false)]
    [InlineData("/home/u/APP/MyWidgetTokens.exe", "/home/u/app", false)] // Review Focus 4
    public void Installs_only_when_running_outside_app_dir(string exe, string appDir, bool expected)
    {
        Assert.Equal(expected, SelfInstall.NeedsInstall(exe, appDir));
    }
}
```

- [ ] **Step 3: Run and verify they fail**

Run: `dotnet test pill/Pill.Core.Tests 2>&1 | tail -5`
Expected: build error. `CollectorFiles` and `SelfInstall` do not exist yet.

- [ ] **Step 4: Implement** per the Interfaces block. Normalize resource names with `\` → `/` because `%(RecursiveDir)` uses the build host's separator.

- [ ] **Step 5: Run tests**

Run: `dotnet test pill/Pill.Core.Tests 2>&1 | tail -3`
Expected: `Passed!`.

- [ ] **Step 6: Commit**

```bash
rtk git add pill/Pill.Core pill/Pill.Core.Tests
rtk git commit -m "feat(pill-core): extract embedded collector; decide when to self-install"
```

---

### Task 5: App: self-install, shortcuts, embedded collector, diagnostics wiring

**Files:**
- Modify: `pill/Pill.App/Pill.App.csproj` (embed collector)
- Modify: `pill/Pill.App/App.xaml.cs` (self-install before the mutex; extract before starting the collector)
- Create: `pill/Pill.App/Installer.cs` (OS side: kill old instance, copy, shortcuts, relaunch)
- Modify: `pill/Pill.App/CollectorHost.cs` (new command, env and failure tracking)
- Modify: `pill/Pill.App/MainWindow.xaml.cs:51` (pass `collector.Failure`)
- Modify: `pill/publish.sh` (build only)

**Interfaces:**
- Consumes:
  - `AppPaths.AppDir`, `AppPaths.CollectorDir`, `AppPaths.StatusFile`
  - `CollectorCommand.Arguments`, `CollectorCommand.Environment`
  - `CollectorFiles.Extract`, `SelfInstall.NeedsInstall`
  - `CollectorFailure.*`
  - `PillPresenter.Build(..., collectorFailure)`
- Produces: `CollectorHost.Failure : string?`, read by `MainWindow.Refresh`.

- [ ] **Step 1: Embed the collector** in `Pill.App.csproj`:

```xml
<ItemGroup>
  <EmbeddedResource Include="..\..\collector\**\*.py" Exclude="..\..\collector\tests\**"
                    LogicalName="collector/%(RecursiveDir)%(Filename)%(Extension)" />
</ItemGroup>
```

- [ ] **Step 2: Write `Installer.Run(AppPaths paths) -> bool`** (`true` = this process must exit). When `SelfInstall.NeedsInstall(Environment.ProcessPath!, paths.AppDir)`:
  1. `Process.GetProcessesByName("MyWidgetTokens")`, filtered by `MainModule.FileName` inside `AppDir`, then `Kill()` and `WaitForExit(5000)`. The old collector exits on stdin EOF.
  2. `Directory.CreateDirectory(AppDir)`, then copy `Environment.ProcessPath` to `AppDir\MyWidgetTokens.exe`, overwriting.
  3. Create `MyWidgetTokens.lnk` in `Environment.SpecialFolder.Programs` and `Environment.SpecialFolder.Startup`. Reuse the PowerShell `WScript.Shell` snippet from the current `publish.sh`, launched via `powershell.exe -NoProfile -Command`.
  4. `Process.Start` the installed exe, then return `true`.

  On any `IOException`, `UnauthorizedAccessException` or `Win32Exception`: return `false` and keep running from the current location. A failed install must never leave the user with no pill.

- [ ] **Step 3: Wire `App.xaml.cs`.**
  - First line of startup, before the mutex: `if (Installer.Run(AppPaths.Default())) { Shutdown(); return; }`.
  - After the mutex is acquired: `CollectorFiles.Extract(typeof(App).Assembly, paths.CollectorDir)`, wrapped in `try`/`catch (IOException or UnauthorizedAccessException)`. If extraction fails, the collector will fail and surface as `collector_failed`.

- [ ] **Step 4: Wire `CollectorHost`.**
  - Build `psi` from `CollectorCommand.Arguments(paths.CollectorDir)` and copy `CollectorCommand.Environment(paths.StatusFile, Environment.GetEnvironmentVariable("WSLENV"))` into `psi.Environment`.
  - Set `Failure = CollectorFailure.WslMissing` in the existing `Win32Exception` catch.
  - In `OnExited`: `Failure = CollectorFailure.AfterExit(ranFor, File.Exists(paths.StatusFile))`.
  - Clear `Failure` to `null` on a successful `process.Start()`, so a transient failure does not stick.
  - The constructor takes `AppPaths` instead of the old settings fields.

- [ ] **Step 5: `MainWindow.Refresh`:** pass the host's `Failure` into `PillPresenter.Build`. Give `MainWindow` a `Func<string?>` so it does not hold the host.

- [ ] **Step 6: Trim `pill/publish.sh`** to the `dotnet publish` command plus `echo "Gerado: pill/publish/MyWidgetTokens.exe (rode-o no Windows para instalar)"`. Delete `dest`, the running-instance check, the copy and the shortcut block.

- [ ] **Step 7: Build and check hardcoded paths**

Run:
```
pill/publish.sh 2>&1 | tail -2
rtk proxy grep -rn "lfsouza\|ProjetosPessoais\|Ubuntu-24.04" collector pill --include='*.py' --include='*.cs' --include='*.sh'
```
Expected: the build succeeds, `pill/publish/MyWidgetTokens.exe` exists, and the grep prints nothing.

- [ ] **Step 8: Manual verification on this machine** (user `luizf`, `Ubuntu-22.04`)
  1. Close any running pill. Copy `pill/publish/MyWidgetTokens.exe` to `/mnt/c/Users/luizf/Downloads/` and run it from there with `cmd.exe /c start`.
  2. Expect: `%LOCALAPPDATA%\MyWidgetTokens\app\MyWidgetTokens.exe` exists, `collector\main.py` exists, both `.lnk` files exist, and within ~10 s `status.json` appears with `claude` and no `antigravity` entry. Note: `agy` exists on this machine, so `antigravity` **will** appear here; that is correct.
  3. Run the Downloads copy again while the pill is open. Expect: the old instance closes, a new one starts, and exactly one `MyWidgetTokens.exe` process remains (`tasklist.exe /FI "IMAGENAME eq MyWidgetTokens.exe"`).
  4. Check the old `pill.json`: the `distro`/`collectorPath` keys disappear after moving the pill once.

- [ ] **Step 9: Commit**

```bash
rtk git add pill/Pill.App pill/publish.sh
rtk git commit -m "feat(pill): self-install single exe with embedded collector; no hardcoded user/distro/repo paths"
```

---

### Task 6: Docs for the team

**Files:**
- Modify: `pill/README.md`
- Modify: `docs/superpowers/specs/2026-12-18-token-usage-pill-design.md` (sections 2, 5.5, 5.6 and the install/build section)

- [ ] **Step 1: In `pill/README.md`, add a "Para o time" section at the top**:
  - **Pré-requisitos:** WSL instalado, Claude Code logado **dentro do WSL** e `python3 --version` ≥ 3.10 na distro padrão.
  - **Instalar:** baixar `MyWidgetTokens.exe` e dar dois cliques. No aviso do SmartScreen: **Mais informações → Executar assim mesmo**.
  - **Atualizar:** abrir o `.exe` novo; ele substitui o antigo.
  - **Remover:** Sair na bandeja, apagar `%LOCALAPPDATA%\MyWidgetTokens` e o atalho `MyWidgetTokens` em `shell:startup` e no Menu Iniciar.
  - **Diagnóstico:** "WSL não instalado" e "coletor não iniciou…".

  Replace the old "Instalar / atualizar" and "Usar" lines that mention `lfsouza`, `publish.sh` installing, and `-d Ubuntu-24.04`.

- [ ] **Step 2: In the 2026-12-18 spec,** mark sections 5.5 and 5.6 and the target environment line as *"Substituído por `2026-12-20-team-install-design.md`"*, with a one-line summary each. Do not rewrite their history.

- [ ] **Step 3: Verify**

Run: `rtk proxy grep -rn "lfsouza\|Ubuntu-24.04" pill/README.md collector/README.md`
Expected: nothing.

- [ ] **Step 4: Commit**

```bash
rtk git add pill/README.md docs/superpowers/specs/2026-12-18-token-usage-pill-design.md
rtk git commit -m "docs: team install instructions; point old spec sections to team-install design"
```

---

## Before distributing (not a code task)

Run the published `.exe` on **one teammate's** machine and confirm that `status.json` has `claude.five_hour`/`weekly` filled in. This validates the `oauth/usage` format on their plan, which is still the riskiest unverified assumption (spec §5).
