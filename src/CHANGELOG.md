# Changelog - Mother Core

## [Unreleased]

### Added

- Almanac `planet` records use the existing centre position and safe-radius fields (gravity well), serialize like other local records, and do not expire. 
- `Configuration.Parse(text)` parses configuration text and returns `null` if it is not valid. `Configuration.Section(ini, section)` returns a section's keys and values in order. Modules should read INI through these rather than creating their own `MyIni`; see the README, "Reading Configuration". All of Core's section reads (variables, commands, hooks, predicates, rules, surfaces, channels) now use them.
- `BaseModule.FindOwner(registry, name)` returns the first construct script whose registered names include `name`, or 0.

### Changed

- Build tools now share one Roslyn pipeline for optimization and keyword removal, with compilation checks, accurate character-saving calculations, shared identifier allocation, and failure-safe writes. Localized UTF-8 text and BOMs are preserveinvalid encoding is rejected without modifying the script. `RemoveKeywords.ps1` remains a compatibility wrapper but now also requires the .NET SDK. 
- Added build-tool regression/integration tests and dedicated documentation in `build/README.md` (installed at `Core/build/README.md`).
- `BlockSet` keeps one rule chain per state, 
- Construct attach reuses the shared grid search, 
- Block Custom Data has a single loader
- The script size optimizer keeps a collection alias on a `new` expression when only the variable's declared type has to be reverted.
- Condition rules are read from configuration when loading starts, rather than one at a time between loading steps.
- `BlockCatalogue` is now the only record of block state. `BlockCatalogue.Monitor(block, read, handle, preserveState)` registers a block; each check reads its state once (previously up to three times) and runs the handler on a change. Handlers read the previous state from the public `BlockCatalogue.BlockStates`, which is updated after the handler runs. About 500 characters smaller in every script, and fewer instructions per check.
- With `preserveState` (used when modules re-register after a construct refresh), a state change made during the refresh is now reported on the next check. Previously it was dropped until the state changed again.

### Removed

- `CommandBus.FindInstanceWithCommand` and `FindInstanceWithImportantCommand`. Use `BaseModule.FindOwner(commandBus.ConstructCommands, name)` or `BaseModule.FindOwner(commandBus.ImportantConstructCommands, name)`. `IntergridMessageService.FindInstanceWithView` remains.
- `IBlockStateHandler`, `BaseModule.PreviousStates`, `BaseModule.GetBlockCurrentState`, `HasBlockStateChanged` and `OnBlockStateChanged`, and `BlockCatalogue.RegisterBlockForStateMonitoring`. Use `Block<T>().Monitor(...)`, `RegisterBlockTypeForStateMonitoring` or `BlockCatalogue.Monitor`, and `BlockCatalogue.BlockStates` for the previous state.

## [1.2.1] - XX Nov 2026

### Added

- `[general] updateFrequency` in the Programmable Block's Custom Data sets how often the script runs: `1`, `10` or `100` (`Update1`, `Update10`, `Update100`). It is applied at boot and on every config reload, so it changes without a reboot. When it is not set, the frequency passed to the `Mother` constructor is kept (`Update10` by default). `Clock.TickSeconds` follows the active frequency. The setting is not written to new Custom Data.
- Releases now include the build tools in `build/` (`MotherCore.targets`, `RemoveKeywords.ps1` and the `ScriptOptimizer` sources), so scripts built outside the Mother repo can shrink their packaged script the same way Mother OS, Mother GUI and MAPS do. Import `Core\build\MotherCore.targets` from the script's `.csproj`; see the README, "Build Tools". Needs the .NET SDK, and is skipped without failing the build if the optimizer cannot run.

### Changed

- Reduced packed script size by sharing block-configuration finishing logic and the common terminal/display indicators, and naming the internal condition-reader delegate.

### Fixed

- Better whitespace trimming in commands and hooks fixes bug where control-logic keywords are being misintepreted ie. `\tif`.
- Inline `if`, `elseif`, `else` and `end` keywords are now case-insensitive. 
- Supplying an individual control-flow keyword through a variable now fails the routine explicitly instead of executing the following steps unconditionally.

## [1.2.0] - 4 Nov 2026

### Added

- `DisplayModule` display claims: `Claim` records which script holds a display and broadcasts a `view` release to the others, `Holds` reports whether a claim is still valid, and `Release` forgets it. `IntergridMessageService` treats a view activation with an empty `View` as a release, so scripts no longer compete for the same display.
- Condition vocabulary is shared across the construct. A property, predicate or state word that only another script defines (Mother GUI using MAPS's `altitude` or `inspace`, or Mother OS's `charge`) now works in `when` rules and inline `if` / `elseif` with nothing registered in the script that uses it. Scripts advertise the names they define in the existing `sync` ping (`Props`, `Preds`, kept in `IntergridMessageService.ConstructVocab`, with `ConstructVocabChangedEvent` when a set changes), and the owner evaluates the condition and replies over a new construct-only, read-only `cond` route. A name registered locally is always evaluated locally, and only a condition no local block answers is sent out. Conditions are batched, one request per owner per cycle. See `specs/construct-shared-conditions.md`.
  - `when` rules on a remote name keep their state on the script that holds the rule, use the last answer received (and act on a reply as soon as it arrives, not on the next pass), and go false when the owner stops answering. A rule on a name no script defines yet is kept and starts working when the owner appears.
  - `if` and `elseif` on a remote name pause the routine until the owner answers. `[general] condTimeout` (seconds, default 2) sets how long, and the step then fails with `no answer from script <id> for <name>`.
  - API: `ConditionModule.Begin` (starts an `if` evaluation, returning a result or a poll handle), `Check` (true, false or unanswered), `Answer`, `Ask`, `Flush` and `Names`; `IntergridMessageService.SendAwaitedRequest`.
  - Costs about 4,100 characters in Mother OS, MAPS and Mother GUI.
- Text compare in `if` and `elseif`: `if $MODE == parked;` and `if $MODE != parked;` compare two values as text, ignoring case. It takes exactly two values and `==` or `!=`, with no options, and runs after variables are resolved, so `$MODE` is the value set earlier in the routine with `var/set`. An undefined variable stays as literal text and does not match. Other three-value forms still fail with `bad syntax`. Rules (`when`) do not get it. Costs about 160 characters in Mother OS, MAPS and Mother GUI.
- `ConnectorModule` now registers connector `status` (`unconnected`, `connectable`, `connected`) with conditional logic, so every script can test a connector (`if "Dock" connected`), including ones without extension modules such as Mother GUI. `connected` and `connectable` are state words of `status`. The `disconnected` predicate is not part of Core: Mother OS registers it in `ConnectorExtensionModule`.
- Conditional logic (phase 1). One condition, `<target> <predicate>` or `<target> <property> <operator> <value>`, is evaluated by the new `ConditionModule` and bound two ways:
  - `[rules]` section: polled `when` rules in the Programmable Block's Custom Data, or in a block's own Custom Data (where `this` is that block). Steps after `when` run when the condition becomes true, and steps after an optional `else;` run when it becomes false. Rules fire on the change only, and are rebuilt when config or the construct changes. The shared interval is `[general] ruleInterval` in seconds (default 0.5, applied at boot).
  - `if` / `else` / `end` steps in any routine (`[commands]`, `[menu:...]`, rule bodies, `[hooks]`). Steps in a branch that does not run are skipped without resolving variables, blocks nest, and a block still open at the end of a routine or called command is closed.
- Properties `enabled`, `working`, and predicates `on off working broken`. Operators `<  >  ==  !=`, values as numbers, ratios (`20%`) or state words (`locked`). Groups aggregate by average, or with any for on/off and state properties. `ship` targets the grid's controller.
- Block specific vocabulary is not part of Core. Extension scripts register the properties, predicates and state words of the blocks they own, so Core stays light and a grid only knows what its scripts provide (Mother OS: `charge`, `fill`, `status`, `low`, `locked`, ...; MAPS: `speed`, `moving`, `gravity`, `altitude`). `BaseModule.Block<T>()` makes this one line each in `Boot()`: `.Number`, `.Flag`, `.Status` (an enum with its state words), plus `RegisterPredicate` on `BaseExtensionModule`. Several modules can register the same property for the block types they own, or add their own rows to the same predicate (`low` is a battery, tank and air vent row), and registering the same property for a block type again has no effect. `ConditionModule.RegisterProperty<T>`, `RegisterPredicate` (with an optional default band), `RegisterWords` and `Word` are the underlying API, and the vocabulary starts clean on every boot.
- `[predicates]` section in the Programmable Block's Custom Data adds or replaces a predicate (`low = charge < 30% | fill < 20%`) and its default band (`low.band = 8%`) without changing a script.
- Conditional logic (phase 2). Operators `<=` and `>=`. `when` options `--band` (hysteresis), `--for` (debounce), `--cooldown` and `--every` (per-rule interval), and `--at` (predicate threshold, also on `if`). `<` and `>` get an implicit band (2% of a ratio, or 1 unit), and predicates can carry their own default band (`low` 5%, `critical` 3%). Inline `elseif`. The block properties and predicates added in this phase (`mode`, `stockpile`, `oxygen`, `position`, `angle`, `locked`, `attached`, `detected`, `occupied`, `dampeners`, `handbrake`, `effectiveness`, `gravity`, `moving`, status for jump drives, air vents and pistons, and the matching predicates) are registered by Mother OS and MAPS.
- `BlockCatalogue.ReplaceThisKeywordWithBlockName` is now public.
- `BaseModule.Block<T>(prefix)` returns a `BlockSet<T>` that groups registrations for one block type so the type is written once: `Block<IMyPistonBase>("piston").Command("stop", Stop, msg).Number("position", b => b.CurrentPosition).Monitor(b => b.Status, OnChange)`. `.Command`, `.Number`, `.Flag`, `.Status` and `.Monitor` are equivalent to `RegisterBlockCommand` and `RegisterBlockTypeForStateMonitoring` (whose handler receives the block as `T`) and the condition registration below. `RegisterBlockCommand` and `RegisterBlockTypeForStateMonitoring` are unchanged, except the latter is now `protected internal`. `.Monitor(read)` without a handler dispatches state changes to `.On<TEvent>(state, hook)` declarations, each of which emits the event with the block and runs the block hook (default `"on" + state name`), replacing hand-written `if/else` state handlers: `.Monitor(b => b.Status).On<AirVentPressurizedEvent>(VentStatus.Pressurized)`.
- `RegisterCommand(name, minArgs, run, usage)` on `BaseModule`, `Mother` and `CommandBus` registers a command as a lambda that closes over the module, so a simple command needs no class, field, constructor or `Name` override: `RegisterCommand("clear", 0, c => { ClearConsole(); return ""; })`. Fewer than `minArgs` arguments are answered with `usage` (default `CommandBus.Messages.NoArgumentsProvided`) without calling the lambda. It is backed by the new `LambdaCommand`; keep a command class only for commands that hold their own state. Core's `help`, `halt`, `boot`, `clear`, `print`, `get`, `set`, `var/set`, `connector/lock` and `ping` now use it (about 600-700 characters off Mother OS and Mother GUI), with names, registration order, guards and responses unchanged.
- `TerminalCommand.GetIncrement(value)`, `IsShared()` and `GetDistributedValue(...)` give lambda commands the helpers `BaseModuleCommand` offered. The protected `BaseModuleCommand` versions remain and forward to them.

### Updated-
- **Breaking:** the `connector/lock`, `connector/unlock` and `connector/toggle` commands (and `ConnectorModule.LockConnector`, `UnlockConnector`, `ToggleConnector`) are no longer part of Mother Core. `ConnectorModule` still monitors connectors, emits `ConnectorLockedEvent`, `ConnectorUnlockedEvent` and `ConnectorReadyToLockEvent` and runs the `onLock`, `onUnlock` and `onReady` hooks, which `BlockCatalogue` relies on. Scripts that want the commands register them from their own module (Mother OS does, in `ConnectorExtensionModule`). Mother GUI and MAPS no longer have these commands.
- Set update frequency to `Update1`
- Reduce the script size by about ~1,000 characters. The build now removes the `public` keyword from top-level types since these are no longer needed after build.
- Reduce the script size by about 2.7K (Mother Core), 3.4K (Mother OS), 3.0K (Mother GUI) and 3.2K (MAPS). The post-pack `ScriptOptimizer` now also (a) replaces repeated `List`, `Dictionary` and `HashSet` types such as `Dictionary<string,object>` with generated one-character subclasses (declarations, parameters, return types and `new` only; casts, `is`, `as` and type arguments are untouched, and any site that stops compiling is put back), and (b) drops `public` from members that nothing outside their own type uses. No source changes are needed, and the output is verified to compile before it is written.

### Fixed

- Fixed "script too complex" in Mother OS, Mother GUI and MAPS when a large `[rules]` section was loaded, found on the Nova Blade configuration (20 rules, 152 steps). Three causes, all in how the rules are rebuilt:
  - A script loaded the `[rules]` of every other programmable block on the construct as if they were block-local rules, so Mother GUI and MAPS ran Mother OS's rules too (and acted on them twice). `ConditionModule` now loads the script's own `[rules]` and those of other blocks, and skips other programmable blocks. A `BlockConfigChangedEvent` for a programmable block no longer rebuilds the rules; the script's own change arrives as `SystemConfigChangedEvent`.
  - The rules were rebuilt all at once, once per event, in a single cycle, and several events could land in one cycle. The rebuild now runs one rule per cycle from `ConditionModule.Tick`, the old rules keep running until the new ones replace them, and changes that arrive during a rebuild share one more pass. Predicates from `[predicates]` still apply at once. Rules are loaded a few cycles after boot instead of at once.
  - A script rewrote its own Custom Data (`var/set --save`, or the defaults written on `Reload`) and every script on the construct, itself included, then saw an outside change and rebuilt its rules, reloaded its configuration and surfaces. `BlockCatalogue.Accept` records a configuration the script wrote itself, so it is not reported as a change.
- `Configuration.Reload` no longer resets variables set at runtime. A variable keeps its runtime value unless its entry in `[variables]` was edited since the last load. A reboot still starts from the Custom Data.
- Costs about 700 characters in Mother OS, MAPS and Mother GUI (optimizer counts: OS 99,275, GUI 99,243, MAPS 96,955).
- Fixed "script too complex" error at boot resulting from long commands strings such as ASCII-art splash screens. Whitespace collapsing, command splitting and term parsing now jump between quotes and delimiters instead of visiting every character.
- Fixed infinite loop when unpacking a remote (`@grid`) routine if a command shares its name with a variable it references (ie. `Foo=| $Foo;`). `$name` variable references are no longer expanded as commands, whole-word matching is exact, and expansion is capped at 3 passes.
- Remote routines now expand the command library once per routine instead of once per command.
- Fixed "script too complex" on grids with thousands of blocks (found on Lotus Station, Mother GUI). `BlockCatalogue` re-read the Custom Data of every terminal block in one cycle, once a second, and again as the last step of boot. The refresh now reads at most 100 blocks per cycle, stops early once 40% of the instruction limit is used (`Mother.IsOverBudget`), and waits a second after each full pass. Blocks are still checked for changes once a second on a small grid, and take proportionally longer on a large one.
- `BlockCatalogue` no longer copies the monitored blocks every cycle, `Mother` no longer copies its module list every cycle, and `GetModule<T>()` remembers which module answers to each type.
## [1.1.4] - 2026-10-19

### Added

- Add `halt` command that stops all current and future command execution.
- Add `ConstructRefreshedEvent` emitted by `BlockCatalogue` when any construct refresh completes (merge/unmerge, attach/detach, or full refresh). Modules can subscribe to this event to re-register blocks after grid topology changes.
- `RegisterBlockTypeForStateMonitoring` now accepts an optional `preserveState` parameter. When `true`, existing state history is preserved for already-known blocks and only new blocks are initialised. This prevents in-flight state transitions from being discarded during a construct refresh.
- Scripts now share `views` like commands, so that [Mother GUI](https://lukejamesmorrison.github.io/mother-docs/MotherGUI/) can render views from ay script running Mother Core.

### Updated
- Reduce size of Mother decal on displays so that it is less imposing.
- Options now support double-quotes for richer values:
 ```ini
 view/go "Cockpit:1" MainMenu --title="Custom Title"
 ```

### Fixed

- Fixed bug removing line breaks from custom data when saving a variable using the `var/set` command with the `--save` option.
- Fixed bug where the absorbed grid after a merge did not detect unmerge events. `Mother` now refreshes `GridTerminalSystem` and `CubeGrid` each run cycle so block discovery is always current.
- Fixed "Block not found" errors when hooks fire immediately after a merge or unmerge event. Hooks are now deferred to pending lists and drained only after `ConstructRefreshedEvent` fires, ensuring block topology is fully resolved before lookup.
- Fixed potential duplicate block registration in `BlockCatalogue` when grid topology changes. `AddBlocksFromGridsCoroutine` now deduplicates incoming blocks by `EntityId`.


## [1.1.0] - 2026-05-12

Version 1.1 marks a major milestone in the Mother project.  Any script running Mother Core will now share command libraries so that new scripts become plugins to your existing cluster of Mother scripts. It also introduces several quality of life improvements to support advanced command development.

### Added
- The `IntergridMessageService` and `CommandBus` have been updated to automatically sync with local instances of Mother Core and share command libraries. This means that any Mother-script can call commands of another without any additional effort from the player. Just load the script into a new programmable block and the scripts will handshake during boot.

- **Important Commands** - Commands can now be marked as *important* using the `!` prefix. Important commands take priority over local commands on other Mother Core instances on the same construct. This is useful when multiple instances define the same command but you want one instance to be the authoritative source.

    **Example - Programmable Block Custom Data (Instance A)**
    ```ini
    [commands]
    ; This command will be called by all instances on the construct
    !dock=connector/lock DockingPort
    ```

    **Example - Programmable Block Custom Data (Instance B)**
    ```ini
    [commands]
    ; This local command will be ignored in favor of Instance A's important command
    dock=echo "Local dock command"
    ```

    When Instance B runs `dock`, it will execute Instance A's important command instead of its own local command.

- **Force Local Commands** - Use the `!!` prefix when running a command to force local execution, bypassing any important commands defined on other instances.

    **Example - Execute in Terminal**
    ```bash
    # Run the important command from another instance (default behavior)
    dock

    # Force run the local command, ignoring important commands
    !!dock
    ```

- Players can now override the instance name via configuration. This allows a programmable block to declare its own name rather than deferring to the grid name. This is useful for subgrids with unusual names that should act as the "main grid" from Mother's perspective.

    **Example - Programmable Block Custom Data**
    ```ini
    [general]
    name="Slave 2"
    ```

- Players can now user *variables* in their commands and routines.
    
    **Example - Programmable Block Custom Data**
    ```ini
    [variables]
    PLAYER=Dave

    [commands]
    greeting=screen/print BedroomDisplay "Good morning, $PLAYER"
    ```

     **Example - Execute in Terminal**
    ```bash
    greeting
    # => Good morning, Dave!
    ```

- Commands can now accept arguments which allows players to write dynamic rountines for various use cases. We use double curly braces to annotate an overrideable parameter. We also provide a default value.

    **Example - Command Definition in Custom Data**
    ```ini
    [commands]
    greeting=screen/print AirlockScreen "Hello, {{player:Space Engineer}}!"
    ```

    **Example - Execute in Terminal**
    ```bash
    # without parameter
    greeting
    # => Hello, Space Engineer!

    # with parameter
    greeting --player=Agentluke
    # => Hello, Agentluke!

    # with spaces
    greeting --player="Ellen Ripley"
    # => Hello, Ellen Ripley!
    ```

- The `DisplayModule` from Mother OS has moved most capability to Core so that scripts can use some of Mother's foundational logic for rendering content to a screen or the terminal window. Map logic has been moved to the [Mother Autopilot System (MAPS)](#) script

- Commands and Routines may now be executed in *parallel*.  This is particularly useful when you want to separate multiple processes without depending on each other. We use curly braces `{}` to wrap a parallel routine:

    **Example - Programmable Block Custom Data**
    ```ini
    [commands]
    ; wait, then open AirlockDoor1, then open AirlockDoor2
    openAirlock=wait 5; door/open AirlockDoor1; door/open AirlockDoor2;

    ; wait, then open both airlock doors at the same time
    openAirlock=wait 5; {door/open AirlockDoor1} {door/open AirlockDoor2}
    ```
- The `ColorHelper` utility class now support hexidecimal color values.
- Add `NumberHelper` utility class with a generic `Parse<T>` method for converting string values to numeric types.
- `BaseModuleCommand` now includes `IsSharedMode()` and `GetDistributedValue()` helper methods to support distributing values across multiple blocks. This enables commands to implement a `--share` flag for cumulative operations.
- The Block Catalogue will now automatically update when merge blocks are merged/unmerged.
- The `BlockCatalogue` will now automatically update when attaching/detaching mechanical blocks (Rotor, Hinge, Piston).
- Add `MechanicalBlockModule` to handle mechanical block state changes.
- Add `rename` command to set the grid's custom name. Use the `--unique` option to append a random integer for uniqueness.
- `Almanac` now tracks grid orientation (`Forward` and `Up` vectors) for improved navigation and docking operations.
- `Almanac` now validates records on load and periodically removes stale grid records that haven't pinged within 5 minutes.
- `AlmanacRecord` now includes `SafeRadius`, `UnicastId`, and orientation data (`Forward`, `Up`) for enhanced grid tracking.
- `IntergridMessageService` now elects a relay instance per construct for external communication and syncs commands across construct instances.
- `IntergridMessageService` now supports Almanac synchronization via the `almanac` route to share grid position data across instances.
- `CommandBus` now maintains registries for `ConstructCommands` and `ImportantConstructCommands` to track commands available on other Mother Core instances.
- `CommandBus` now handles external command requests via relay and internal construct commands directly via `localcmd` route.
- `Mother` now includes a `SafeZone` bounding sphere for collision avoidance during flight planning.
- Add `boot` command to manually trigger the system boot process.
- Add `var/set` command to dynamically set a variable from the terminal or a command routine.
- Add `onBoot` hook to run logic when the script is finished booting.

### Changed
- Task Queue in `CommandBus` is now a `List`.
- Changes to the Programmable Block custom data no longer force a system reboot. Instead, modules should listen for the `SystemConfigUpdatedEvent` so that when the system configuration changes, the modules can update their internal configuration without needing to reboot the system.
- Remove Mother Core dependency on a Remote Control block. Remote control specific logic has been migrated to MAPS. Ship speed, gravity and mass are now determined from the first available `IMyShipController`, if found.

### Fixed
- Fixed issue where Almanac was not updating grid name and cannot be targeted when changing the name. When a grid's name changes, it will now be broadcasted on the construct, and through defined channels.
- Fixed issue with setting hooks on the programmable block instance for blocks on the grid. Hooks for blocks can now be defined in the programmable block's custom data and are updated automatically.
- All displays now render a random empty sprite to force a refresh each render cycle. This is to mitigate a bug when rendering displays in multiplayer.


### Remove
- Remove `FlightPlanningModule`, `FlightControlModule`, and `DockingModule`. These modules have been moved to the [Mother Autopilot System (MAPS)](https://lukejamesmorrison.github.io/mother-docs/MotherAutopilotSystem/) script.

## [0.2.14] - 2025-08-15

### Added
- Add `ALMANAC` display target to print the list of Alamanc records to the screen as a companion for the `MAP` display.
- Add `VersionManager` as part of Configuration module which will automatically update the programmable blocks Custom Data to help players update versions. This will be closely maintained and controlled for bloat as new versions are released.  

### Updated
- The communications system has been refactored to support simultaneous communication on multiple channels at once. This requires changes to the programmable block's custom data.
    - All communications are now set in the `[channels]` section of the custom data.
    - Players can communication on the open public channel using the `*` channel name without a password ie. `*=`
    - Players can communication on a private channel using `<channel>=<passcode>` ie. `Channel1=secret123`
- Position data is now send in default message headers reducing the complexity of the ping operation.
- Security class is now a `Utility` rather than a `Core Module`.
- Move `block/` commands to `TerminalBlockModule` extension module and out of Mother Core.

## [0.2.13] - 2025-06-28
### Added
- Add `boot` command to trigger system boot process.

###
- Fixed critical bug preventing large grids from booting due to a "script too complex" error.  The boot process has been refactored this appears to have resolved the issues. This comes at the cost of a slightly longer boot depending on the number of registered modules.

### Updated
- Updated how increments are handled in `BaseModuleCommand`.

### Fixed

## [0.2.12] - 2025-04-29
### Added
- Add Air Vent hooks:
    - `onPressurized` => triggered when state is *Pressurized*.
    - `onPressurizing` => triggered when state is *Pressurizing*.
    - `onDepressurized` => triggered when state is *Depressurized*.
    - `onDepressurizing` => triggered when state is *Depressurizing*.

- Add Piston hooks:
    - `onExtended` => triggered when state is *Extended*.
    - `onExtending` => triggered when state is *Extending*.
    - `onRetracted` => triggered when state is *Retracted*.
    - `onRetracting` => triggered when state is *Retracting*.

- Add `block/toggle` command to toggle a block on and off.

### Updated
- Update Door hooks:
    - `onOpen` => triggered when state is fully *Open*.
    - `onOpening` => triggered when state is *Opening*.
    - `onClose` => triggered when state is fully *Closed*.
    - `onClosing` => triggered when state is *Closing*.
- Updated `Instructions.readme` to include Discord channel.

### Fixed
- Fixed critical bug caused by Fieldwork update (1.206).  This bug was related to how the programmable block API resolves a `List<>` when being enforced by an interface.  The solution was to use the new `MemorySafeList<>` type provided by Keen. We're back baby!

## [0.2.11] - 2025-04-18

### Added
- Add `CockpitModule` to manage cockpit blocks. Players can now use the `onOccupied` and `onEmpty` hooks.
- Add `dampeners/on` and `dampeners/off` commands to enable control of thruster dampeners.
- Add `handbrake/on` and `handbrake/off` commands to enable control of the handbrake on a grid.

### Updated
- All system modules are now decoupled and registered as either an `ICoreModule` or `IExtensionModule`.  This allows for better management of modules and their dependencies during boot and throughout runtime activities.
- Refactor Extension Modules and commands to use new BaseExtensionModule methods.
- Update file structure to isolate Mother OS modules from Mother Core.
- Rename `WaypointCommandQueue` to `WaypointRoutineQueue` for better context.
- Event subscription from within Extension modules is now much easier and uses the event type vs. name for filtering.
- Hinge and Rotor angle tolerances have been improved to 0.1 degrees.
- The `screen/print` command now support line breaks with the `\n` character with the message string.
- Move `print`, `clear`, and `help` commands into core modules where they belong.
- Move `FlightPlanner` to extension modules and rename to `FlightPlanningModule`.
- Move `DisplayManager` to extension modules and rename to `DisplayModule`.
- Move `get` and `set` commands to LocalStorage module.

### Fixed
- Fix bug related to leading and trailing spaces in tag definitions with a block's custom data.
- Fixed bug preventing pistons from extending correctly. This was related to the Activity Monitor not watching the piston correctly following a refactor of the ActivityMonitor.
- Fix bug where targeting a non-existant tag would throw an exception.  This is now handled gracefully and players are notified when a tag cannot be found.
- Fixed bug that was preventing `Connector.onUnlock` hook from firing in some cases.
- Romote Control block is now correctly set from the Block Catalogue.
- Fixed bug preventing LocalStorage from saving properly between program cycles.

### Removed
- Removed Controller classes. This has turn out to be an unecessary abstraction at this state. Modules can handle their own request handling for now.
- Remove logic for rendering lines to a text display. This logic will be re-evaluated when Mother GUI begins development.
- Remove `CommunicationsModule`. These capabilities are handled via other modules.
- Remove `NavigationModule`. These capabilities are handled via other modules.

## [0.2.10] - 2025-04-07

### Added
- Add `Terminal` core module to separate Terminal and Display responsibilities due to their difference in use and implementation.
- Add `SpriteFactory` to manage sprite creation and rendering.
- Add **Tags**.  Blocks can now be targeting using tags that are defined with a block's Custom Data. This makes it easy to target groups of blocks without worrying about group merging and hiding with the grid terminal.
- `BaseExtensionModule` now provides accessor for BlockCatalogue.GetBlocksByName().

### Updated
- Extension modules and commands have been refactored for size.
- Refactor DisplayManager to abstract sprite management.  Some display manipluation has also been migrated into the `Display` class.
- Refactored core modules for file size.

## [0.2.9] - 2025-03-30

### Added
- Add `screen/print` command to allow players to print custom messages to an LCD screen.
- Add `ScreenModule` to manage interacts with LCD screens.
- Add `MergeBlockModule` to manage merge blocks and processes.  Merge block development is ongoing and will require some hacking to make work correctly. Stay tuned.
- Add groundwork for *Docking Procedure* logic to work with flight plans correctly.
- `FlightControlSystem` can now control thruster dampeners.


### Updated
- The `dock` command will now only use connectors that are power on and in an `Unconnected` state.
- Docking request/responses now adhere to a response code system defined in `Response`.
- The `IntergridMessageService` now creates responses with a mandatory response code.
- Docking sequences have been improved for use in space with failsafe checks to ensure smooth docking. Planetary testing still ongoing and failsafes should prevent crashing. Use planetary docking with caution for now.
- `ColorHelper` now holds logic for converting and retreving colors for use in commands and modules.
- `BaseExtensionModule` now contains more common method accessors for modules to use ie. `Subsribe()`, `Emit()`.
- Update boot logic of `Mother` to ensure extension modules can access all core modules and services during boot.
- Mother now uses the the max radius around the grid as a safe zone for flying procedures. Grids send safe radius as part of their standard message Header.

### Fixed
- Resolve error when trying to run `fcs/stop` command without an active flight plan.
- Grids no longer remain in a 10 degree rotated position during final landing phase.  Rotation is nessecary to jolt the grid into motion.  This feels unecessary and I am still exploring a fix to eliminate this behaviour.

## [0.2.8] - 2025-03-20

### Added
- All `IMyTerminalBlock` blocks can now be controlled via `BlockModule`.  Players can use the `block/on` and `block/off` commands to toggle blocks on and off.  This includes blocks like Refineries, Turrets, and Button Panels.
- Add `IBlockStateHandler` to help with block state management.
- Add `DoorOpenedEvent` and `DoorClosedEvent`.
- Add `DockingModule` and `dock` command.

### Update
- BlockCatalogue block loading has been improved for performance.
- BaseExtensionModule has been expanded to abstract away more common capabilities for developers.
- Hooks are now triggered on `Doors` when activatd by the player.  Due to the new aporoach to block state management, hooks can easily be fired from player interactions, or by Mother via commands. 


## [0.2.7 - Hotfix 1] - 2025-03-15

### Update
- Modify command parsing for improved performance.
- Updated ConnectorModule performance when scanning for connector state changes.


## [0.2.7] - 2025-03-14

### Added 
- Added `gear/auto` command to control the autolock state of landing gear and magnetic plates.
- Add `gyro/face` command to orient to grid towards a **GPS waypoint**. A future update will enable facing towards Almanac records. Not useable in-game yet but will be part of autodocking update coming soon.
- Add `piston/speed` command to set the speed of a piston.
- Add `SensorModule` to allow players to make use of sensor blocks.  Players can use *hooks* to trigger events when a sensor detects an entity.
    - Hooks: `onDetect`, `onClear`

### Updated
- `rotor/lock` and `rotor/unlock` commands now set upper/lower limits to enable rotation without specific angle defnitions via the `rotor/speed` command.
- `piston/speed`, `rotor/speed` and `hinge/speed` commands now accept increment/decrement options to adjust speed while in motion. ie. `rotor/speed Rotor1 2 --add` will increment the current rotor speed by 2 RPM.

## [0.2.6] - 2025-03-06

### Added 
- Add `block/action` command to enable players to run block actions current available via the a timer block / toolbar.  See `BlockModule`.
- Add `IMyMedicalRoom` to Block Catalogue.
- Add `pb/run` command to run other programmable blocks with an argument.
- Map displays can now be scaled and centered on a position in 2D and 3D (experimental).

### Updated
- Refactor Request & Response creation to factory method in `IntergridMessageService`.
- Connector hooks are now also triggered when using the keyboard shortcut `P` or manipulating the connector via the toolbar.
- Local programmable blocks are no longer rendered on the map display.

### Fixed
- Fixed ambiguity in command execution from wait command.  Commands should now execute in parallel vs. sequentially (in some cases).
- Mother now correctly loads LCD displays on subgrids.

## [0.2.5] - 2025-02-16

### Added
- Add `ICoreModule` and `BaseCoreModule` to aid with decompling and simplifying core module behaviours.
- Modules can now register blocks with BlockCatalogue to improve decoupling. This delegates block definition to the Modules, but allows management to remain within the BlockCatalogue.
- The BlockCatalogue now also accesses block-level CustomData to enable block-level configuration. I am working on zooming the map display among other items.
- Players can now acces block `hooks` via a block's CustomData.  This allows players to circumvent the event controller when automating localized systems, like an airlock.
- Add `piston/stop` command for stopping a piston while in motion. Note that pistons do not lock like a Rotor or Hinge.
- Players can use `this` in place of the block name when running a hook from a block's custom data. ie. A door can close itself with `door/close this;`.
- Added the following block hooks that can be defined with a block's own customData:
    - BlockModule - all blocks.
        - `onOn` => triggered when Mother turns a block on with `block/on <block>`
        - `onOff` => triggered when Mother turns a block off with `block/off <block>`
    - DoorModule - doors.
        - `onOpen` => triggered when Mother opens a door with `door/open <door>`
        - `onClose` => triggered when Mother closes a door with `door/close <door>`
    - ConnectorModule - connectors.
        - `onLock` => triggered when Mother connects a connector with `connector/lock <connector>`
        - `onUnlock` => triggered when Mother disconnects a connector with `connector/unlock <connector>`
- Block hooks can be defined within Mother's customdata to trigger events on blocks.  This allows for localized automation of blocks.


### Updated
- Block Catalogue now manages `IMyTerminalBlock` vs `IMyFunctionalBlock` types for greater flexibility.
- Rename `IModule` to `IExtensionModule`
- `RemoveKeywords` build script now removes `private` and `readonly` keywords during build.
- Add core modules now conform to `ICoreModule` interface.
- Module accessors updated.
- Move Request + Response related events to `Core/Modules/IntergridMessageService`.
- Display scaling is now improved and will be accessible via block level configuration in a future update.

### Fixed
- `DoorModule` commands are fixed in documentation.  Doors may be opened with the `door/open` and `door/close` commands.
- Mother can now run on programmable blocks connected via a subgrid without issue.
- Mother now correctly updates groups and blocks when a connector connects/disconnects.

### Removed
- Deprecate `QueryController` in favour of newest Request/Response pattern.


## [0.2.4] - 2025-02-12

### Added
- Add script to remove redundant keywords for target environment (programmable block script interface)
- Add `SoundModule` to manage sound blocks with the following commands:
    - `sound/set`
    - `sound/play`
    - `sound/stop`

- Drills, Welders, and Grinders can now be controlled using the following commands:
    - `block/on`
    - `block/off`

- Add `AirVentModule` to manage air vents with the following commands:
    - `vent/pressurize`
    - `vent/depressurize`
    - `vent/toggle`

### Updated
- Script instruction block now contains link to Discord server - https://discord.gg/aPa2UGHy.
- Configuration is now updated with missing defaults on boot and Recompile. This will reduce errors related to invalid configuration in CustomData.  Mother will not replace existing values.
- Cockpit map displays now have improved scaling.  I will add the ability to set custom scales in a future update.

### Fixed
- The `piston/distance` command now correctly accepts a `speed` option.
- Default configuration in documentation now uses correct sytnax.
- `print` command now works correctly.


## [0.2.3] - 2025-02-02

### Added
- Add `wait` command to introduce delays in commands and routines.

### Updated
- Update map display icons for better differentiation.
    - GPS Waypoints are diamonds
    - Grids are circles
    - Mother is a triangle
- Update documentation with more notes and images.
- Removed redundant BlockCatalogue documentation.
- Add `W` indicator to show when Mother is waiting to execute a command in time. See `wait` command.
    

## [0.2.2] - 2025-02-01

### Added
- Set line limit of terminal output to 20. Funny enough, this is the biggest source of performance loss.
- Add Mother logo to displays. The Empire must grow.
- Add `LandingGearModule` to support landing gear operations
    - `gear/lock`
    - `gear/unlock`
    - `gear/toggle`

- Add `TankModule` to support oxygen and hydrogen tanks.
    - `tank/stockpile`
    - `tank/share`
    - `tank/toggle`

### Updated
- System actions (ie. refresh almanac)  are now queued using the `Clock` to run, based on their criticality.
- Refactor `TerminalRoutine` to handle targeting and unpacking logic. `TerminalCommand` now only apply to local execution. 
- Refactor `CommandBus` to handle local and remote commands based on a `TerminalRoutine` vs. `TerminalCommand`.
- Update documentation links and examples.
- Update `IntergridCommunicationService` to use unpacked strings for transmitting remote commands
- Update sprite drawing in `DisplayManager`.

### Fixed
- Rotors now rotate in correct direction based on angle and with reset in the opposite direction to 0 degrees.


## [0.2.1] - 2025-01-30

### Added
- Add `Clock` core module.  Mother now runs on a 1 second loop by default.
- Add batteries to BlockCatalogue.
- Add `Batterymodule` to enable the following commands:
    - `battery/charge`
    - `battery/discharge`
    - `battery/auto`
    - `battery/toggle`

### Updated
- CommandBus is now more efficient at nesting local commands and routines into flight plan routines.
- CommandCheatsheet links and examples have been updated.
- hidden `hinge/reset` and `rotor/reset` commands from documentation.  They are unreliable at this time. Please use `hinge/rotate` and `rotor/rotate` to reset hinges and rotors for now.
- Commands and routines are automatically trimmed and sanitized when created.

### Fixed
- The Almanac is now correctly storing waypoints following the setting of a flight plan and loaded on Recompile.
- Fixed issue with `rotor/rotate` speed defaulting to 2 RPM when a negative value is used as the `speed` value. Speed is now unsigned, and only angle will determine the direction of rotation.

## [0.2.0] - 2025-01-28

### Added
- Add CommandQueue to support the queueing of commands in time and at waypoints in a flight plan.
- Runtime can now be set in CustomData via `general.update_frequency`. It defaults to Update100 (every 1.6 seconds). 10 may be used to toggle Update10 (6 times per second).
- Local commands can now be triggered by using an underscore `_` as the first character in the command string. ie. `_PowerOff`. This ensure that a grid can have local definitions of custom commands that can be targeted remotely.
- Add generalized `block/on` and `block/off` commands to support power toggling of functional blocks.

### Updated
- Flight plans now have separate `Loaded` and `Active` states for better control of autopilot.
- CommandBus can now queue commands for execution at a later time.
- Flight plan string can how include commands and routines to execute at a given waypoint:
    - `nav/set-flight-plan "GPS:Waypoint1:123:456:789:#FFFFFF:{light/color Light1 red; CustomCommand;...}"`
- Add `off` option got `light/blink` command and updated documentation.

### Fixed
- Rotors and hinges now correctly lock when stopping.
- Custom commands can now correctly be chained together in a routine.


## [0.1.4] - 2025-01-25

### Added
- Current flight plan is now displayed on `MMAP` displays.

### Updated		
- Grids not transmit updated positions while in motion.
- NavigationModule refactored into FlightPlanner core module.
- Flight plan progress is now commited to log. Use `MDEBUG` to view debug/log screen.

### Fixed
- Hide request payload in terminal.


## [0.1.3] - 2025-01-24

### Updated
- All messages between programmable blocks now contain position information.
- Almanac displays now update as a result of pings and messages from other grids.

### Fixed
- Security module now correctly retreives config. (Bool from String error)
- Fixed bug causing the Almanac to fail on a purge.


## [0.1.2] - 2025-01-23

### Updated
- The `timer/start` command now supports the `delay` option to allow custom delays.

### Fixed

- Hinges now work correctly when called as part of a group.
- Fixed error when passing options to `hinge/rotate` and `rotor/rotate` commands.
