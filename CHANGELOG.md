# Changelog

All notable changes to JASS# are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).
Versions follow Semantic Versioning.

## [Unreleased]

## [0.3.0] - 2026-12-27

### Added
- Square-bracket collection expressions for arrays, lists, queues, stacks, observable collections and dictionaries. Existing brace initializers remain supported.
- VS Code hover, completion details and parameter help from adjacent plain and XML-style documentation comments.
- Target-typed `new()` and `new(args)` in typed declarations, assignments, returns, arguments and initializers. VS Code infers local constructor signatures and writable members from simple typed contexts.
- Collection initializers for arrays, List, Queue, Stack, ObservableCollection and Dictionary. Plain sequences use Lua table literals. Dictionary pair entries reject duplicate keys and indexer entries allow replacement.
- Object initializers for writable instance fields and properties. Constructor arguments and member expressions execute once in source order. The standalone Heroes sample exercises nested objects, custom setters and callbacks.
- IntelliSense for `using` directives with project namespaces, built-in modules and dotted paths. Object initializers offer writable members of project classes.
- Conditional `constexpr` functions with early returns and compile-time support for `Math.Min`, `Max`, `Clamp`, `Abs` and `InverseLerp`. All branches are checked for purity. Only the selected branch is evaluated.
- Readonly structs with positional or explicit constructors, interface support and equality by stored fields. The compiler can replace temporary structs with Lua locals when only their components are used.
- Portable TileGrid coordinates and half-open bounds, a headless Lua sample, and VS Code support for struct navigation, constructor signatures and the `rostruct` snippet.
- C#-style extension methods with static binding, overload resolution and single evaluation of the receiver. Math and BitFlags work in both build modes.
- VS Code completion, signatures, project navigation and the extmethod snippet. The standard library extension catalog is generated from JASS# source during packaging.
- Compile-time namespace and local `constexpr` values, pure functions and static methods. Dynamic calls remain available to Lua. The standard library folds constant `Math.Pi`, `DegToRad`, `RadToDeg` and `Lerp` calls.
- VS Code highlighting, navigation and snippets for `constexpr`. The standalone rules sample covers time conversion, bit masks and angles.
- Expand small `[Inline]` numeric expressions at compile time. Calls with side effects retain single evaluation, and discarding a result no longer returns from the caller.
- Compile-time overload resolution for instance methods, static methods and constructors. Constructor chains support `base(...)` and `this(...)` on a single instance.
- VS Code signature help for local class overloads and constructor initializers. A headless sample checks inheritance, event subscriptions and overloads in Lua 5.3.
- On-demand emission of collection helpers with shared dependencies and a single null sentinel per Lua script.
- User-defined generic classes with invariant type arguments, typed constructors, instance members, events and nested type substitution. Lua shares one implementation per class.
- Portable Signal<T>, Pool<T>, Result<T> and ObservableValue<T> modules. CI runs a standalone example with nested messages and pooled objects.
- VS Code generic class navigation, type argument substitution for completions and signature help.
- Instance and interface properties with automatic storage, expression and block accessors, private setters, computed values and constructor initialization of get-only auto-properties.
- Single-statement if/else branches, VS Code property navigation, prop and propnotify snippets, and a headless property binding example.
- Interface event contracts, INotifyPropertyChanged and disposable one-way PropertyBinding with a standalone telemetry example.
- Typed UnitEvents for death, damage, hero levels, spell casts and effects. Slider, edit box and checkbox events include the triggering player and value. Failed registrations clean up their triggers and can be retried.
- Instance events with Action or named void delegates, ordered snapshot dispatch, duplicate subscriptions and removal by bound method identity.
- ObservableCollection<T> with typed CollectionChanged notifications, indexed replacement, moves and iteration in either build mode.
- ButtonFrame.Clicked and GameTimer.Tick adapters, a Warcraft example with Lua runtime tests, and VS Code event symbols and completions.
- Infer lambda parameters from Action, Func and named delegate signatures. Accept expression bodies and preserve block lambdas in both project modes.
- Exercise two-way Lua callbacks in a standalone telemetry example and inferred event handlers in the portable simulation.

### Fixed
- Decline local renames that could change a captured name in an expression lambda.

## [0.2.0] - 2026-12-23

### Added
- Go to Definition, Find All References, incoming and outgoing call hierarchy, reference CodeLens and scoped rename for parameters and local variables in VS Code.
- Prototype-aware SLK field snippets in VS Code and the independent `objects fields` metadata query.
- Portable Scheduler, StatusEffects, SpatialGrid and four-way A* Pathfinding with VS Code completions.
- JASS# Symbols project explorer, live document outline, breadcrumbs and VS Code type hierarchy for classes and interfaces.
- Optional SLK metadata validation, typed unit and ability field helpers and category-aware VS Code suggestions.
- Portable StateMachine and Events modules with directed transitions, elapsed time and cancellable one-shot listeners.
- Object Editor W3O v1 pack/split commands and optional WTS name resolution for catalogs.
- Portable Stats, Loot and Easing modules with VS Code completion and Lua runtime tests.
- Bilingual GitHub Wiki generation and local documentation link checks in CI.
- Warcraft III object file readers and writers for w3u, w3t, w3a, w3h, w3q, w3d and w3b, versions 1–3.
- Compile-time ObjectData declarations, standalone objects export, rawcode catalog generation and staged map merging with archive verification.
- VS Code completion for object initializers, imported rawcodes and portable gameplay helpers.
- Headless Timing, Randomness and Targeting modules with executable Lua examples.

### Fixed
- Emit the correct Unreal field type for ability cooldowns in the object example.
- Consume the statement terminator of standalone increment and decrement expressions.

## [0.1.1] - 2026-12-21

### Added
- Compile-time folding of `FourCC("ABCD")` literals into integer rawcode IDs; dynamic arguments continue to use the runtime helper.
- Moved the initial built-in unit and ability rawcode catalogs into `Warcraft3.Units` and `Warcraft3.Abilities` standard-library modules; qualified imported rawcode constants are folded at compile time, replacing the compiler-specific `J.Units` / `J.Skills` special case.
- Added a dedicated xUnit test project for compiler and Lua code-generation behavior, executed by CI.
- Added signature/catalog coverage tests for the Warcraft III 3.0.0/3.0.1 native additions and explicit exclusion tests for unverified hidden/third-party natives.
- Added bilingual Russian/English wiki guides and a Warcraft API audit documenting retail API coverage and exclusions.
- Added a complete English README alongside the Russian README.
- Added typed `Action` and `Func` callbacks, including parameterless `Func<TResult>`, plus user-defined named `delegate` declarations. Codegen preserves delegate type identity across namespaces and infers invocation result types; lambda, method-group, and callback-contract behavior is covered by compiler regression tests.
- Added validation for known Warcraft callback contracts on method groups, lambdas, and named-delegate values while preserving raw `code` pass-through compatibility.
- Added compile-time `nameof` for validated identifiers, types, fields, and methods; the compiler emits string literals without runtime reflection.
- Added dedicated regression tests for existing inferred and explicitly typed `Dictionary<TKey, TValue>` foreach support.
- Added a repository-level .NET SDK pin for the latest .NET 11 servicing SDK and aligned CI with the .NET 11 SDK channel.
- Added stable-release publishing to the Visual Studio Code Marketplace using Marketplace Trusted Publishing (GitHub Actions OIDC), without a long-lived publishing PAT.

## [0.1.0] - 2026-11-18

- CLI check/build commands and map builds now reject collisions among emitted Lua identifiers (functions, classes, global fields, top-level constants, enum members, and generated enum helpers) instead of silently allowing later chunks to overwrite earlier ones. Namespace runtime isolation remains a separate future change.

- Added opt-in `strictUnknownCalls` project configuration to promote unknown function-call and unresolved statically typed method-call diagnostics from warnings to errors in check, build, Warcraft III map builds, and headless builds. The default remains permissive for external Lua functions.

- Removed `BlzGetHUDScale` from the native registry: it appeared in a transient Warcraft III patch build but is absent from the later 3.0.1 PTR native set.

### Documentation
- Added project scaffolding instructions and directory layouts for Warcraft III and headless projects.
- Documented the current restriction on parameterized base constructors and added a regression check.

### Added
- Centralized the compiler and VS Code extension version in `Version.props`.
- Added expression-bodied methods, operators, and namespace-level functions.
- Added C#-style Allman brace formatting on type and document formatting.
- Added an always-available Lua build status-bar command, including in headless projects.
- Added explicit command activation and editor toolbar/context-menu entries.
- Added Lua runtime integration tests for hook execution, early returns, native delegation, cross-module ordering, one-time finalization, and Unicode string indexing.
- Added Lua runtime coverage for Math, Vector2/Vector3, and geometry boundary cases.
- Added tag-driven GitHub Releases: CI validates the version, extracts release notes from `CHANGELOG.md`, and publishes assets only after all test jobs pass.
- Added a Windows compiler archive alongside the VS Code VSIX in GitHub Releases.

### Fixed
- Checker now registers imported declarations before the current namespace, matching Lua code generation precedence when symbol names overlap.
- Timer and group wrappers now handle failed native-handle creation safely; timer starts and group iteration ignore null callbacks, and group membership operations reject null units.
- Floating-text and lightning helpers now reject null unit/color arguments before forwarding to native APIs.
- RPG ability cooldown access normalizes negative level indices and negative cooldown durations.
- Ability, inventory, and combat-stat wrappers now reject null native owners; ability field access also handles abilities that are not present on the unit.
- Frame wrappers now treat null native handles as disposed, avoiding native calls and invalid destruction after failed frame creation.
- Corrected `Strings.LastIndexOf` for multibyte UTF-8 text and overlapping matches.
- Headless smoke coverage now proves that a project builds without `main`, `config`, or `OnInit`.
