# Working on Fuju.Toolkit

Fuju.Toolkit holds extension components for Fuju (a code editor, a rich text editor, charts, others), each a package
of its own, built on Fuju's public API from the packages published on nuget.org. Fuju itself, its rules in full and
its documentation are in [eimsound/Fuju](https://github.com/eimsound/Fuju); its `AGENTS.md` governs where this file
says nothing. These are the owner's rules for anyone, agent or person, who changes this repository. Where a rule
answers a question, act on it instead of asking.

- **A component uses Fuju's public API only.** What a component needs from Fuju and cannot get through it is a change
  to Fuju, made in its repository, not worked around here.
- **A component is named `Fuju.<what it is>`**, in one word where one will do (`Fuju.Editor`, `Fuju.RichText`,
  `Fuju.Charts`), without "Control", "Kit" or "Extension".
- **A component follows Fuju's rules for controls**: Native AOT and trim safe, no reflection, drawn with the design's
  tokens and presenters, its own values sourced, mirrored layout, steady frames that allocate nothing.

## The repository

- `src/Fuju.<X>/`: a component, one package. `src/Directory.Build.props` holds what every component shares: the
  package's metadata, licence, symbols and source link, the trim and Native AOT analyzers, warnings as errors, the
  reference to `Fuju`.
- `tests/Fuju.<X>.Tests/`: its tests, with Fuju.Testing (`tests/Directory.Build.props` references it and the
  component).
- `samples/Gallery/`: an application with a page for each component, to see and drive a component while writing it;
  `tests/Gallery.Tests` opens every page.
- `Fuju.Toolkit.slnx`: every project. CI (`.github/workflows/build.yml`) runs on every push to `main` and every pull
  request, on Linux arm64: each project under `tests/` in a job of its own, published and run once as a Native AOT
  executable. A component's code is the same on every system, so one system runs its tests.
- The version of Fuju's packages everything builds against is the version of `Fuju.Sdk` in `global.json`.

## Adding a component

For a component `Fuju.<X>` (here `Fuju.Charts`, namespace `Fuju.Charts`):

1. **The project**: `src/Fuju.Charts/Fuju.Charts.csproj`, with its description, tags and references beyond `Fuju`:

   ```xml
   <Project Sdk="Microsoft.NET.Sdk">

     <PropertyGroup>
       <Description>Charts for Fuju: ...</Description>
       <PackageTags>ui;gui;native-aot;fuju;charts</PackageTags>
     </PropertyGroup>

     <ItemGroup>
       <PackageReference Include="Fuju.Fluent" Version="$(FujuVersion)" />
     </ItemGroup>

   </Project>
   ```

2. **Its README**: `src/Fuju.Charts/README.md`, the package's page on nuget.org: what it is, how to reference it, an
   example. Links in it are absolute (nuget.org does not resolve relative ones). The package cannot be made without it.
3. **The code** in `src/Fuju.Charts/`, under namespace `Fuju.Charts`, following the rules above and Fuju's
   `docs/skills/fuju-ui/`. Public members have documentation comments (a missing one is an error).
   A component's own words, shown or read by a screen reader, are messages in `src/Fuju.Charts/Strings/en.json` with a
   file for each language of Fuju's controls beside it. `src/Directory.Build.props` generates the internal
   `ComponentText` from them, and `src/Shared/ComponentStrings.cs` gives the public `ChartStrings` its `Current` and
   `UseLocale()`. A word Fuju's `ControlStrings` has is read from there. Text is read inside a binding or a semantic
   description so that it follows a change of language, and numbers and dates are written with `UiLocale`, not the
   thread's culture. A test switches the language and sees the text follow.
4. **The tests**: `tests/Fuju.Charts.Tests/Fuju.Charts.Tests.csproj` is one line, `<Project Sdk="MSTest.Sdk" />`;
   the tests mount the component with `UITest.Mount(() => new Chart(...))` (see [Testing](#testing)).
5. **The gallery page**: `samples/Gallery/Pages/ChartsPage.cs`, a `static Node Content()` showing the component in the
   states worth seeing; a `ProjectReference` to `../../src/Fuju.Charts/Fuju.Charts.csproj` in
   `samples/Gallery/Gallery.csproj`; and `new("Fuju.Charts", ChartsPage.Content),` in `Pages.All`
   (`samples/Gallery/Pages.cs`), alphabetically.
6. **The solution**:

   ```sh
   dotnet sln Fuju.Toolkit.slnx add --solution-folder src src/Fuju.Charts/Fuju.Charts.csproj
   dotnet sln Fuju.Toolkit.slnx add --solution-folder tests tests/Fuju.Charts.Tests/Fuju.Charts.Tests.csproj
   ```

7. **The README's list**: in `README.md`, the component's line describes what it does now, and the status line names
   it.
8. **Check and commit**: `dotnet build Fuju.Toolkit.slnx`, `dotnet test --project tests/Fuju.Charts.Tests`,
   `dotnet test --project tests/Gallery.Tests`, `dotnet pack src/Fuju.Charts`; commit, push, and see the run of
   "Build and test" pass. It finds the new test project by its directory.

## Releasing a component

Release each component as needed from a commit on `main` whose CI passed. Its package version must match the
full `Fuju.Sdk` version in `global.json`, including the preview number. This applies to first releases too.
Components can skip versions. If nuget.org already has that version, wait for the next Fuju release.

1. **Choose the core version** by updating `Fuju.Sdk` in `global.json` to the published Fuju version and testing
   the components against it. To pack that version locally, run `dotnet pack src/Fuju.Charts -p:FujuRelease=true`.
2. **Check without publishing** in Actions > Release > Run workflow on `main`. Enter the package name as
   `component` and leave `publish` unchecked. Equivalently, run

   ```sh
   gh workflow run release.yml -R eimsound/Fuju.Toolkit -f component=Fuju.Charts
   ```

   The run checks that the component exists, that nuget.org does not have the version yet and that `NUGET_USER` is
   set, packs it, and checks the package: its name and version, the commit, the licence and `NOTICE`, the README,
   each dependency already on nuget.org, symbols with source link to the commit and no build machine's paths. The
   summary lists the files; the run's `packages` artifact holds them.
3. **Publish**: the same with `publish` ticked (`-f publish=true`). The run publishes only a commit that is on `main`
   and that "Build and test" passed on when it was pushed; the tests are not run again. The package is on nuget.org
   once nuget.org has validated and indexed it, usually within a quarter of an hour.

A component that references another component depends on that one's package at the version being packed, which must
be on nuget.org first: the check fails otherwise.

## Testing

- **Components are tested with Fuju.Testing**: it mounts a component without opening a window, acts as a user would,
  moves time, and captures what is drawn with a software renderer that draws the same on every machine.
- **A test must reach its verdict on CI.** A test that depends on a real desktop (a GPU, a compositor, the frame rate,
  the fonts installed, the keyboard layout, a window manager, a visible desktop session, timing) is not written: it is
  not made to pass with `Inconclusive`, and nothing is installed in CI for it. What it would have checked is driven by
  hand in the gallery, as development activity.

## Building and testing

```sh
dotnet build Fuju.Toolkit.slnx                      # everything
dotnet build src/Fuju.Charts                         # one component
dotnet test --project tests/Fuju.Charts.Tests        # one component's tests
dotnet test --solution Fuju.Toolkit.slnx             # all tests
dotnet publish tests/Fuju.Charts.Tests -c Release -r osx-arm64   # its tests as CI runs them, a Native AOT executable
dotnet run --project samples/Gallery                 # the gallery
dotnet pack src/Fuju.Charts                          # the package, in artifacts/package/release/
```

## What belongs in the repository

The repository holds what the product needs to be **built, shipped, and verified on every change by public CI**.
Everything else is **development activity**: do it, use what it tells you, leave nothing of it behind.

- **Checking something once is development activity.** A measurement, an experiment, a probe, a click-through, a
  capture of a system's values: run it from a scratch directory outside the repository, put its conclusion where it
  belongs (the code, a test, the guide), and delete the instrument and its output.
- **A test earns its place as a regression guard**: it can fail because of a later change somewhere else in the
  product. A check that could only fail when its own subject is edited did its work the first time it passed.
- **CI is the environment.** A script, a path or a setting that only works on one person's machines (a host name, a
  user directory, a desktop session, containers driven from a laptop) is that person's tool; keep it outside the
  repository.
- **Add things when they are needed.** A tool, an option or a fallback kept for a need that has not appeared is
  removed.
- **Clean up after yourself** on every machine you touch: scratch copies, test applications, registry keys, volumes,
  branches, worktrees.

## Verifying a change

- **Build warm, test narrow, test once.** Work in the one checkout so builds stay incremental; build only the project
  you are editing; never clean. At the end of the work run the tests you added plus the few existing ones the change
  could break, filtered, once; if one fails, fix it and re-run that one. Whole suites and Native AOT publishes are run
  at milestones, when the coordinator of the work decides, and when a check needs the published form.
- **Drive what can be driven.** Before calling behaviour done, exercise it for real where a tool can: press the
  controls through the accessibility interface or UI Automation, read the result back, put a real host or service in
  a throwaway container instead of trusting a stand-in you wrote. This has found real defects every time. It is
  development activity: none of it is committed.
- **Report missing automated checks only.** Name a relevant test that could not run and why. Leave visual checks
  and checks requiring physical hardware out of reports and task lists unless the owner requests them.
- **Trust a result once.** A run that passed is not repeated by the next person to look at the same code.

## Behaviour on each system

Fuju is published to each system as that system's kind of application; it is not identical everywhere.

- **A feature a system has is supported on that system and behaves as the system's own does**: its menus dismiss,
  track and theme the way that system's menus do, an application's lifetime follows the system's convention. Leave
  native behaviour as it is, and leave Fuju's drawn controls behaving as the Fluent controls they follow.
- **On a system without the feature, the same call does nothing and reports no error**, and the application can ask
  whether it is supported. Where doing nothing would leave the user with a dead gesture, Fuju's drawn equivalent takes
  its place.
- **The interface is described once** (one menu description, one notification, one icon) and each system shows it.
- **Probe for a capability, not a version.** Older systems lose features quietly and keep starting.
- **When a feature needs a companion to be usable** (a tray icon needs a way to bring the window back), add the
  companion in the same work and say so in the report.

## An application is its author's

Whatever the system or the user sees of an application built with Fuju carries the application's own declared name
and identifier: window and menu titles, notification and tray identity, registry keys, data and cache directories.
Fuju's name appears in none of them.

**Correct by default.** A default may cost bytes; it may not make ordinary code wrong (local time, text, input) to
save them. Size is won by leaving out what is unused, and an application that does not use a feature carries none of
it.

## Writing

- **Documents and comments say what the software does now**, and why where the reason is not obvious. A boundary is
  stated as behaviour ("On Linux the call does nothing"). What is planned lives in one roadmap; how something was
  found, measured or decided, and by whom and when, lives nowhere in the repository.
- **English** in code, comments, documents and commit messages.
- **Commits** go to `main`, small and logical, one line each: an imperative sentence, capitalised, without a full
  stop, prefix or tag, saying what changed and why where that is not obvious.

## Working with the owner

- **Find the principle behind an instruction and apply it everywhere it reaches**, in the same piece of work. One
  example from the owner stands for its whole class.
- **Decide and proceed.** Bring the owner what is theirs to decide (what the product promises, what becomes public,
  what is deleted for good) with a recommendation, and carry on with everything that does not depend on the answer.
- **Say so when the owner's instruction conflicts with a principle of theirs**; agreeing with a mistake costs more
  than the correction.
- **Report plainly and briefly.** Give the conclusion first, then the changes and the results of relevant checks.

## Where to look

- In [eimsound/Fuju](https://github.com/eimsound/Fuju): `AGENTS.md`, `docs/contributing.md` (adding a control),
  `docs/architecture.md` ("Coding rules"), `docs/guide/` and `docs/skills/fuju-ui/` (building a control in a design's
  style).
