# Mother Core: remaining character-reduction opportunities

Date: 2026-11-16  
Progress updated: 2026-11-17  
Scope: Core source and shared packaging tools. Initial audit plus the implementation follow-up below.

## Progress checklist

- [x] **4A:** Share block-configuration finishing logic.
- [x] **4B:** Share common indicators while preserving caller-specific behavior.
- [x] **4C:** Name the internal condition-reader delegate.
- [x] Rebuild MotherTest, OS, GUI and MAPS in Release and measure final packed savings.
- [x] Run targeted Core and consumer regression tests: 235 passed.
- [ ] Validate 4A-C in game.
- [x] **4D:** Measure an INI-key enumeration helper. (Implemented 2026-11-26 as `Configuration.Section`.)
- [x] **4E:** Measure a shared construct-owner lookup. (Implemented 2026-11-26 as `BaseModule.FindOwner`.)
- [ ] **4F:** Evaluate small direct simplifications.
- [x] **4G:** Evaluate shared mechanical traversal separately, preserving batching and exclusion semantics. (Implemented 2026-11-26; validated in game on a large grid.)
- [ ] Evaluate additional forwarding helpers only with in-game compatibility and instruction measurements.
- [ ] Add final packed-size/headroom enforcement.

**Next low-complexity candidates: 4D and 4E.** The last measured OS output after 4A-C was 100,105 characters, still 105 over the limit. Counts below are the 2026-11-16 measurements, not a new measurement on the progress-update date. Completed items are implemented in the worktree; this checklist does not assert release or in-game certification.

## Implementation follow-up: 4A-C

Implemented on 2026-11-16:

- **4A:** `BlockCatalogue.ApplyBlockConfiguration` shares defaults, tags and hooks. Parsing, configuration assignment, change events and notification remain in the original callers.
- **4B:** `BaseCoreModule.GetCoreIndicators` shares the four common fields. Callers pass their clock and Almanac count, preserving DisplayModule's cached clock and missing-Almanac tolerance, Terminal's required Almanac and terminal-only remote count, and independence from virtual Terminal overrides.
- **4C:** A top-level `ConditionReader` replaces the closed internal `Func<IMyTerminalBlock,double>` uses. The public generic `RegisterProperty<T>` signature is unchanged.

Measured the complete source-to-packed pipeline with fresh Release builds immediately before and after the changes, using full minification and the existing optimizer/keyword passes:

| Consumer | Fresh baseline | After 4A-C | Saved | Remaining headroom |
|---|---:|---:|---:|---:|
| MotherTest | 59,504 | 59,260 | 244 | 40,740 |
| MotherOS | 100,349 | 100,105 | 244 | **-105** |
| MotherGUI | 99,050 | 98,806 | 244 | 1,194 |
| MotherAutopilotSystem | 96,800 | 96,549 | 251 | 3,451 |

These are final decoded character counts after all packaging steps, not optimizer intermediate output or byte lengths. The fresh baselines supersede the audit snapshots for this implementation comparison. All four builds succeeded, with no skipped optimizer passes; their collection-alias counts were preserved. **OS still exceeds the game limit by 105 characters.** No additional optimization items were included.

Validation: **235 targeted NUnit tests passed** (190 Core, 31 OS, 7 GUI, 7 MAPS), including 11 new cases covering both configuration-loading paths and event order, indicator field order/spacing and terminal overrides, missing-Almanac behavior, and Func-based property registration with unsupported/NaN reader skipping and first-answer precedence. No in-game testing was performed.

The remainder of this report retains the original audit, estimates and isolated experiments for context; they are not the implemented deltas above.

## Implementation follow-up: 2026-11-26

- **Optimizer alias revert scope:** when a compile error traces to an explicitly typed variable, [AliasRewriter](../build/ScriptOptimizer/AliasRewriter.cs) now reverts only its declared type, keeping an aliased `new` initializer (`var` declarations still revert whole). Saved 114 characters each on MotherTest, OS and GUI, and 128 on MAPS (same source, old vs new optimizer).
- **BlockSet state rules:** [BlockSet](../src/Modules/BlockSet.cs) stores one chained `Func<T,object,bool>` per state instead of a list of `KeyValuePair<Func<object,bool>,Action<T>>`, preserving first-match declaration order. Saved 209 (MotherTest), 182 (OS), 207 (GUI) and 207 (MAPS) characters.
- **4G, shared mechanical traversal:** `AttachGridsCoroutine` now calls `BfsConstructCoroutine` with an optional `known` set (defaulting to the result set, which excludes nothing extra). Known grids are neither collected nor crossed; the start grid is always queued; repeat dequeues still count toward the 40-grid batch. Saved 275 characters each on MotherTest, OS and MAPS. GUI was not measured cleanly because its own source was changing during the build. New test: attaching a grid that bridges two construct grids.
- **4D, configuration sections:** `Configuration.Section(MyIni, section)` returns a section as an ordered name→value dictionary. All eight Core enumerations (variables, commands, block and PB hooks, predicates, rules, surfaces, channels) use it instead of `GetKeys` plus per-key `Get`. Rules are now read as a snapshot when loading starts rather than per key between yields. Saved 285 (MotherTest), 309 (OS) and 275 (MAPS) characters. GUI built at 99,237, but its source was also changing.
- **4E, shared owner lookup:** `BaseModule.FindOwner(registry, name)` replaces the three first-match scans. `CommandBus.FindInstanceWithCommand`/`FindInstanceWithImportantCommand` were removed (only CommandBus and its tests used them); `IntergridMessageService.FindInstanceWithView` remains as a forwarder because MotherGUI calls it. Saved 56 characters each on MotherTest, OS and MAPS.
- **Configuration-owned parsing and one block loader:** `Configuration.Parse(text)` (null when invalid) replaces BlockCatalogue's three `new MyIni` + `TryParse` sequences. `ParseAndRegisterBlock` and `ApplyBlockConfiguration` were folded into `LoadBlockConfiguration(block, isNew)`: `isNew` (initial load and newly added blocks) always stores and never reports a change; the refresh path is unchanged, including event order and its existing quirk that a block unknown to `BlockConfigs` while working is applied but not stored. BlockCatalogue still owns `BlockConfigs` and load timing, so module load order is unaffected. Saved 115 (MotherTest), 116 (OS) and 114 (MAPS). New test: a block added while working is stored without a change event.
- **Consumers use Configuration for INI:** MAPS `FlightPlanningModule` reads `[waypoints]` with `Configuration.Section`; GUI `MenuModule` parses with `Configuration.Parse` and builds both named and inline menus through one `LoadMenu(ini, section, name)` helper. Saved 61 (MAPS) and 173 (GUI, isolated by rebuilding with only the old `MenuModule.cs`). MAPS 98,782, GUI 99,176; 71 GUI tests pass, MAPS unchanged at 3 pre-existing failures.
- **Block state owned by BlockCatalogue:** `BlockCatalogue.Monitor(block, read, handle, preserveState)` stores one check closure per block, and `BlockCatalogue.BlockStates` (now public) is the only state record. Removed `IBlockStateHandler`, BaseModule's selector/handler dictionaries, `PreviousStates` and its three interface methods; BlockSet and MergeBlockModule read the previous state from `BlockStates`. State is read once per check instead of up to three times. Behaviour change: with `preserveState`, a change during a construct refresh is reported on the next check instead of being dropped. Saved 489 (MotherTest), 509 (OS), 490 (MAPS) and 491 (GUI, source unchanged between builds). Final: MotherTest 57,912, OS 97,317, MAPS 98,292, GUI 98,685. 781 Core, 453 OS and 71 GUI tests pass; MAPS unchanged. Not yet checked in game.

Final Release outputs after all six: MotherTest 58,401, OS 97,826, MAPS 98,843. 780 Core, 17 optimizer, 453 OS and 71 GUI tests passed; MAPS had 3 pre-existing AttitudeModule message failures unrelated to these changes. All of today's changes have been checked in game. The optimizer, BlockSet and traversal changes were confirmed in game (traversal on a large grid).

## Recommendation

**Prefer removing duplicated operations over inventing more minifier machinery.** The current build already removes most easy type-name and keyword repetition. There are still worthwhile opportunities, but this review does not substantiate another low-complexity 5,000-character reduction.

Original recommended order (items 1-2 are now complete):

1. **Done (4A-B):** Share the duplicated block-configuration finishing logic and status-indicator construction.
2. **Done (4C):** Introduce one named delegate for Core's internal condition readers.
3. Measure a small INI-key enumeration helper and a shared construct-owner lookup.
4. Consider four additional call-helper families only after measuring game instruction costs.
5. Treat shared mechanical traversal as a separate, medium-risk refactor, not a minification quick win.

The compile-checked, combined packaging experiments saved **307 characters on OS, 447 on GUI and 500 on MAPS**. These include consumer code, not just Core. They are experimental transformations of existing packed files, not rebuilt or game-certified results. Source-level deduplication could add several hundred characters, but those estimates must be earned with builds.

## 1. Baseline and evidence limits

### Existing packed files, not a fresh Release baseline

These are `.NET string.Length` counts of the existing UTF-8-decoded `script.cs` files under `%AppData%\SpaceEngineers\IngameScripts\local`. Byte length is deliberately not used: minified Unicode identifiers make the files considerably larger in bytes than in characters.

| Consumer | Characters | Headroom below 100,000 | File modification time, local |
|---|---:|---:|---|
| MotherTest, Core proxy | 59,479 | 40,521 | 2026-11-16 21:10:46 |
| MotherOS | 100,373 | **-373** | 2026-11-16 23:15:30 |
| MotherGUI | 99,665 | **335** | 2026-11-16 21:10:58 |
| MotherAutopilotSystem | 97,092 | 2,908 | 2026-11-16 21:10:58 |

All four inputs compiled with zero errors using the existing optimizer's C# 6 `ScriptCompilation` wrapper and the respective consumer's existing Release reference list.

Important qualifications:

- No consumer build or game deployment was performed. These files are not proof that the current source, build settings and deployed scripts match.
- OS was being regenerated externally during this review: it was initially 100,350 characters and subsequently 100,373. Each final experiment used one in-memory input per consumer; the final tables below use the latter snapshot. Freeze the build inputs before implementation comparisons.
- MotherTest registers no extension modules in its entry point, making it a useful Core proxy, but its wrapper and reachable code still mean it is not a pure Core size measurement.
- The earlier 2026-10 counts in [the master size specification](core-size-reduction.md) are historical, not today's baseline.
- Existing unrelated worktree edits were left untouched.

### Method

Read the current optimizer passes, prior specifications, and the relevant Core implementations. A temporary local .NET/Roslyn harness then:

1. Parsed packed scripts using the repository's C# 6 wrapper.
2. Counted actual tokens, member references and exact external invocation overloads.
3. Linked the existing call-helper implementation and enabled candidate allow-list entries in the temporary process only.
4. Tried a named condition-reader delegate and expression-bodied return methods in memory.
5. Recompiled each reported successful result with the same references as its input.

Production source, optimizer files and deployed scripts were not changed by these experiments. Compilation validates binding and accessibility, **not** behavioral equivalence, game whitelisting or instruction budgets.

## 2. What is already paid for

Do not count these as new opportunities:

| Existing mechanism | Current coverage |
|---|---|
| MDK full minification | Renames eligible user-defined identifiers; removes comments and formatting. |
| [VarRewriter](../build/ScriptOptimizer/VarRewriter.cs) | Exact-type local declarations and `foreach` variables, where `var` is shorter. |
| [AliasRewriter](../build/ScriptOptimizer/AliasRewriter.cs) | Profitable constructed collection subclasses; excludes casts/type tests and incompatible sites. |
| [CallHelperRewriter](../build/ScriptOptimizer/CallHelperRewriter.cs) | `string.IsNullOrEmpty`, `Substring`, dictionary `ContainsKey`/`TryGetValue`, and `double.TryParse`. Overloads are distinct candidates. |
| [AccessNarrower](../build/ScriptOptimizer/AccessNarrower.cs) | Eligible public members used only within their own type. |
| [Keyword removal](../build/RemoveKeywords.ps1) | `private`, `readonly`, and top-level type `public` for its supported type declarations. |
| Source abstractions | Lambda commands, `BlockCommand<T>`, `BlockSet<T>`, and shared [Literals](../src/Utilities/Literals.cs). |

The existing constructor-removal proposal and several other ideas remain in the master specification; their old estimates are not measurements of the current code.

## 3. Where the irreducible spelling remains

Selected counts from the packed MotherTest input, excluding the synthetic compilation wrapper:

| Token/reference | Occurrences | Characters occupied by that spelling |
|---|---:|---:|
| `string` | 361 | 2,166 |
| `return` | 272 | 1,632 |
| `public` | 266 | 1,596 |
| `void` | 165 | 660 |
| `new` | 263 | 789 |
| `IMyTerminalBlock` | 56 | 896 |
| `Vector3D` | 22 | 176 |
| `StringBuilder` | 12 | 156 |
| `.EntityId` member name only | 34 | 272 |
| `.Append` member name only | 48 | 288 |
| `.Contains` member name only | 31 | 248 |

These are **cost inventories, not recoverable savings**. Public contracts, generic constraints, method signatures and external APIs often require these tokens.

In particular:

- A subclass cannot stand in for every value implementing a game interface. An `IMyTerminalBlock` wrapper would add casts, forwarding and identity concerns.
- Collection aliases already amortize many long generic spellings; optimizing the original source spelling again double-counts savings.
- A method-name wrapper must repay its declaration, receiver/parameter types, access modifiers and allocated identifier length.
- Named delegates can sometimes replace repeated `Func<...>` signatures without a forwarding call, but they are new types, not C# aliases.

## 4. Prioritized source opportunities

The ranges in this section are **planning estimates of net packed savings per consumer carrying the relevant Core code**, not measured build deltas. They include an allowance for replacement calls/declarations, but not a full MDK repack or identifier reassignment. Do not sum them into a guaranteed budget.

### A. Share block-configuration finishing logic

**Status: implemented and regression-tested; included in the combined 4A-C measurements above.**

**Priority: high. Estimate: 80-160 characters. Complexity: low.**

[BlockCatalogue.LoadBlockConfiguration](../src/Modules/BlockCatalogue/BlockCatalogue.cs) and `ParseAndRegisterBlock` both:

- Test for an empty parsed configuration and apply defaults.
- Check the general section and load tags.
- Check the hooks section and load hooks.

Extract that common tail into one narrowly named method accepting the block and parsed INI. This removes repeated branches, API references and calls without introducing a generic framework.

Keep parsing, change detection, assignment to `BlockConfigs` and event emission in their existing callers. The refresh path is not equivalent to initial registration: its `BlockConfigChangedEvent`, programmable-block `SystemConfigChangedEvent` and player notification must remain in the same order. Do not unify the entire methods.

### B. Share the common indicator string, not the entire public method

**Status: implemented and regression-tested; included in the combined 4A-C measurements above.**

**Priority: high. Estimate: 80-140 characters. Complexity: low.**

[Terminal.GetIndicators](../src/Modules/Terminal/Terminal.cs) and [DisplayModule.GetIndicators](../src/Modules/DisplayModule/DisplayModule.cs) both construct wait, autopilot, activity-monitor and Almanac indicators.

Move those four indicators into a shared Core method. Let Terminal append its remote-script indicator separately.

Behavior that must remain distinct:

- Terminal currently includes the `R<count>` field; DisplayModule does not.
- The display path tolerates a missing Almanac with `?.` and `?? 0`; Terminal does not.
- Terminal's method is virtual. Do not replace DisplayModule's implementation with a call to that overridable method, which could unexpectedly expose extension-specific terminal output on displays.
- Preserve field order and whitespace exactly.

The old approximately 300-character estimate is optimistic after current minification.

### C. Name the internal condition-reader delegate

**Status: implemented and regression-tested; included in the combined 4A-C measurements above.** The isolated experiment below is historical, not an additional saving.

**Priority: high. Compile-checked experiment: 95 characters on MotherTest; 89-95 on the main consumers. Complexity: low.**

[ConditionModule](../src/Modules/Condition/ConditionModule.cs) repeatedly carries `Func<IMyTerminalBlock,double>` in `Term.Read`, `Props`, reader locals and constructed collections.

Use one top-level named delegate, conceptually:

```csharp
public delegate double ConditionReader(IMyTerminalBlock block);
```

Replace only that internal, closed delegate type. Keep the extension-facing `RegisterProperty<T>(string, Func<T,double>, bool)` contract unchanged.

The packed-file trial replaced five type spellings, paid for the delegate declaration, and compiled successfully in all four consumers. It adds no forwarding method call.

Placement matters: the current alias pass rejects script-defined nested types as generic arguments. A nested reader delegate could prevent collection aliasing and consume the anticipated saving. Use a top-level declaration, then verify the complete pipeline.

Do not generalize this into an automatic delegate-alias pass. Other trial replacements, such as `Func<object,bool>` and `Action<string>`, produced compilation errors; a distinct delegate is not interchangeable with `Func`/`Action` values already flowing through contracts.

### D. Return INI keys from a small helper

**Priority: medium. Estimate: 60-120 characters. Complexity: low.**

There are eight source call sites with the same allocate-list, `GetKeys(section, keys)`, iterate pattern, across Configuration, BlockCatalogue, ConditionModule, DisplayTypeResolver and IntergridMessageService.

A helper returning a newly allocated `List<MyIniKey>` can remove the repeated list declaration, `new`, and two-argument API invocation. Prefer returning the list over a callback-taking enumeration API: it preserves normal control flow and avoids an extra delegate per row.

Preserve:

- A fresh list per call; no shared scratch buffer vulnerable to nested calls.
- MyIni's iteration order.
- Existing filtering, name normalization and value conversion in the callers.

Measure after collection aliasing. Eight source uses do not imply eight full generic declarations remain in the packed script.

### E. Share the three construct-owner scans

**Priority: medium. Estimate: 30-70 characters. Complexity: low.**

The two `FindInstanceWith...Command` methods in [CommandBus](../src/Modules/CommandBus/CommandBus.cs) and `FindInstanceWithView` in [IntergridMessageService](../src/Modules/IntergridMessageService/IntergridMessageService.cs) all scan a `Dictionary<long,HashSet<string>>`, returning the first matching key or zero.

Use a shared lookup accepting the registry and name. Preserve public entry points where needed by extensions; account for those forwarding methods before accepting the change.

Keep first-match iteration semantics, important-command priority, and the zero sentinel. `ConditionModule.OwnersOf` returns multiple sorted owners and is not the same operation.

### F. Small direct simplifications

**Priority: opportunistic. Estimate: tens, not hundreds. Complexity: low.**

- [Configuration.Get](../src/Modules/Configuration/Configuration.cs) creates a `List<string>` from `token.Split('.')` only to check its count and index two entries. Use the array directly, retaining the exact-two-parts validation. An array-based implementation removes the collection-construction reference as well as an allocation.
- [ActivityMonitor.UnregisterBlock](../src/Modules/ActivityMonitor/ActivityMonitor.cs) checks `ContainsKey` immediately before `Remove`. For this concrete dictionary and unchanged key, `Remove` already tolerates an absent key.
- Where the receiver is a concrete collection with a `Count` property, `Count()` to `Count` saves only two characters per site. This is a cleanup, not a major size strategy.

Do not globally replace `ContainsKey` plus indexer with `TryGetValue` for character savings. Both method names are already shortened by the optimizer, and the C# 6 out-variable declaration can make the latter longer. Use it where it improves lookup behavior, then measure size.

### G. Reuse the batched mechanical traversal

**Priority: later. Estimate: 250-450 characters. Complexity/risk: medium.**

[BlockCatalogue.BfsConstructCoroutine](../src/Modules/BlockCatalogue/BlockCatalogue.cs) and `AttachGridsCoroutine` repeat queue setup, visited tracking, adjacency enumeration, entity lookup, batch accounting and yields.

Consider extending the existing traversal with one explicit optional exclusion set, rather than adding callbacks or a traversal strategy hierarchy. The attach caller would retain adjacency rebuilding, new-grid loading, group loading and notifications.

This is not a safe textual deduplication:

- Attach traversal does not cross grids already in `ConstructGridIds`.
- The attach start grid is queued even before that exclusion is considered.
- Existing grids must not enter the set of newly added grids.
- Duplicate dequeues count toward the current batch budget.
- Queue/visited state is shared; preserve serialization of refresh operations and `_constructRefreshPending`.
- Keep event timing and terminal yields unchanged.

Test a known-grid bridge, cycles, duplicate neighbors, an already-known start, and attachment/detachment during batched loading. Reject the refactor if preserving these rules requires a more complicated abstraction than the duplicated code.

## 5. More forwarding helpers: measured, but modest

The current [allow-list](../build/ScriptOptimizer/CallHelperRewriter.cs) can express these candidates without a new optimizer architecture.

### Independent trials

Each row independently enabled one additional method family against the packed input. Savings include the **new helper declarations and an additional helper class**. Each retained trial compiled with zero errors.

| Additional family | MotherTest | OS | GUI | MAPS | Comment |
|---|---:|---:|---:|---:|---|
| `StringBuilder.Append` | 75 | 75 | 52 | 40 | Profitable overload was `Append(string)`; do not infer savings for every Append call. |
| `HashSet<T>.Contains` | 62 | 62 | 46 | 64 | 20 qualifying sites on Test; potentially hot condition/traversal paths. |
| `MyIni.ContainsSection` | 30 | 30 | 46 | 33 | Eight sites on Test; recurring refresh work, not exclusively boot. |
| `string.IsNullOrWhiteSpace` | 10 | 33 | 26 | 114 | Most MAPS benefit is consumer-specific. |
| `string.Equals` | 0 | 0 | 0 | 17 | Not worthwhile as a Core-driven change. |
| `string.IndexOf` | 0 | 0 | 0 | 0 | Overload fragmentation and declaration costs erase the apparent gain. |

Enabling the first four together shares their new class overhead:

| Consumer | Helpers | Rewritten sites | Net saved |
|---|---:|---:|---:|
| MotherTest | 4 | 65 | 225 |
| OS | 4 | 66 | 233 |
| GUI | 4 | 72 | 221 |
| MAPS | 4 | 75 | 302 |

These are not forecasts of the exact change to the original optimizer pass. The experiments ran **after** the existing final packaging transformations; integrating the allow-list additions into the original pass can change name allocation, class-overhead sharing and later passes.

### Recommendation

Consider cold-path helpers first; benchmark the others rather than enabling all four automatically. An extra call at dozens of source sites can execute thousands of times in loops.

Do not add game-property wrappers merely because names are long. For example, replacing 34 `.EntityId` uses with a one-character method call would gross at most 170 characters before declarations, and requires distinguishing block and grid receivers. That is a poor trade unless an existing abstraction already needs the operation.

Do not reintroduce `List.ForEach`: the master specification records an in-game "Assembly not found" failure and its revert. Successful Roslyn compilation alone would not overturn that evidence.

## 6. Keyword reduction: smaller than the previous estimate

### Expression-bodied return methods

MotherTest has six remaining methods consisting solely of `return expression;`. Rewriting their bodies to `=> expression;` saved **40 characters**, with zero compilation errors.

By contrast, **26 single-expression void methods saved zero body characters**:

```csharp
void A(){B();}
void A()=>B();
```

The braces and arrow have the same character cost. Converting void methods is therefore not a size optimization by itself. C# 6 also does not support expression-bodied constructors or the later expanded accessor syntax.

### Other syntax inventory

On the packed Test snapshot:

- 37 one-statement blocks occur under `if`, `else`, `foreach`, `for` or `while`: at most 74 brace characters before required separators and safety exclusions.
- Only one adjacent same-type/same-modifier field pair was found: five characters of repeated declaration prefix.
- Eight non-const fields have explicit false/null/numeric-zero initializers: 40 initializer characters before semantic checks.

These are inventories, not implemented savings. Brace removal must protect dangling `else`, scopes and declarations. Default-initializer removal must preserve initialization timing, especially with inheritance. They do not support the previous blanket 300-500-character expectation for syntax compaction.

## 7. Combined compile-checked experiment

Applied in sequence to each final snapshot:

1. Replace the five closed condition-reader delegate spellings.
2. Enable the four profitable forwarding-helper families.
3. Convert eligible single-return method bodies to expression bodies.

| Consumer | Input | Experimental output | Net saving | Compile errors |
|---|---:|---:|---:|---:|
| MotherTest | 59,479 | 59,119 | 360 | 0 |
| OS | 100,373 | 100,066 | 307 | 0 |
| GUI | 99,665 | 99,218 | 447 | 0 |
| MAPS | 97,092 | 96,592 | 500 | 0 |

The OS snapshot had no eligible block-bodied single-return methods in this trial. Consumer syntax opportunities are not uniformly present.

Independent deltas are not additive: new declarations compete for short identifiers. For example, OS's separate helper and delegate deltas sum to 328, but the joint result saves 307. Always judge the final artifact.

Even the experimental combined OS result remains **66 characters over the limit**, while GUI would have only 782 characters of headroom. These changes alone are not a durable capacity solution.

## 8. Ideas not recommended for this round

| Idea | Reason |
|---|---|
| More wholesale string interning | The high-repetition long literals were already consolidated. Under a three-character reference plus a standalone `const string` declaration cost model, none of the remaining tested literals of at least five source characters with three or more uses had positive net savings. Shared declarations may change individual cases; no broad win was established. |
| Shortening protocol/configuration keys | Changes interoperability or user configuration. Reuse constants without changing values. |
| `using` aliases or newer language syntax | The packaged PB body cannot preserve arbitrary `using` aliases; the project targets C# 6. |
| Wrapping every game interface or struct | Cannot transparently substitute for existing API values; casts, forwarding and identity semantics add complexity. |
| Parameterless module construction plus `RegisterModule<T>()` | Moves dependency initialization out of constructors and can alter initialization order across the extension ecosystem. Revisit only with a measured net gain and a lifecycle migration plan. |
| A generic get-or-create framework | Can remove repeated dictionary logic, but generic constraints, declarations and C# 6 locals eat much of the benefit after existing call/type shortening. Measure a concrete use before adding it. |
| Combining message body/header accessors indiscriminately | A common dictionary accessor still needs the two public wrappers and C# 6 out-variable plumbing. Apparent source duplication is not sufficient evidence of net savings. |
| Replacing serializer type tests with alias subclasses | Deserialized ordinary BCL collections must continue to pass `is`/`as` checks. AliasRewriter intentionally preserves these boundaries. |
| Removing modules or changing the command architecture | Outside the low-complexity objective and contrary to the master specification's retained-feature decisions. |

The old `Updated(name,text)` proposal is primarily a consumer opportunity: Core declares `BlockMessages.BlockUpdated`, but this review found no Core use of that success-message constant to consolidate.

## 9. Implementation and acceptance plan

Keep each item independently revertible:

1. **Freeze and rebuild baselines:** Test, OS, GUI and MAPS, Release/full minification, with optimizer logs retained. Record skipped passes, final decoded character counts and source revision.
2. **Implement low-complexity source deduplication:** configuration tail, common indicators, named condition reader; then measure INI keys and owner lookup. Keep only changes with positive final packed deltas.
3. **Validate behavior:** Core tests plus affected consumer tests; add focused assertions for configuration event order, exact indicator output, property-reader registration/NaN skipping and registry first-match behavior.
4. **Try helper additions one family at a time:** run optimizer tests, compile the complete C# 6 scripts, and load in game. Exercise variable substitution, conditions, block refresh and traversal. Measure peak and representative tick instructions, not just boot averages.
5. **Use an explicit runtime gate:** agree an instruction-regression allowance before adopting extra forwarding calls. A proposed starting gate is no instruction-limit failures and no more than 1% regression in representative steady-state tick instructions; reject gains that are not worth their cost.
6. **Evaluate traversal separately:** preserve grid-exclusion and yield semantics; do not bundle it with cosmetic compaction.
7. **Protect headroom:** add a final-output warning threshold, for example 95,000, and a hard failure above 100,000 in a follow-up build change. Count the final decoded script, not bytes or pre-optimizer output. Treat the optimizer's current nonfatal skip messages as a failed size-validation run.

For the initial audit, no production tests were run because no executable repository code was changed. Its evidence consisted of source inspection and the isolated C# 6 compilation experiments described above. The implementation follow-up records subsequent tests and full source-to-packed measurements for 4A-C only; **in-game behavior remains unverified**.

## Bottom line

There is still room to reduce non-minifiable references, but it is now mostly **small amortized wins and carefully scoped deduplication**, not another broad rename pass. Start with shared behavior and the single internal delegate, then decide whether a few hundred additional characters justify more runtime forwarding. Do not budget an unmeasured multi-thousand-character saving from these proposals.
