using IngameScript;
using MotherCore.Tests.Utilities;
using MotherCore.Tests.Utilities.Factories;
using MotherCore.Tests.Utilities.Mocks;
using NUnit.Framework;
using Sandbox.ModAPI.Ingame;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MotherCore.Tests.Module
{
    [Category(TestCategories.LayerModule)]
    public class BlockCatalogueTests : TestBase
    {
        class ConfigChangeObserver : BaseModule
        {
            readonly Action<IEvent, object> OnEvent;

            public ConfigChangeObserver(Mother mother, Action<IEvent, object> onEvent) : base(mother)
            {
                OnEvent = onEvent;
            }

            public override void HandleEvent(IEvent e, object eventData) => OnEvent(e, eventData);
        }

        [Test]
        public void RemovedBlockIsUnregisteredFromConfigurationTagsHooksAndStateMonitoring()
        {
            var door = TerminalBlockFactory.Create<IMyDoor>(
                customName: "Removed Door", customData: "[general]\ntags=removed\n[hooks]\nchanged=rename Wrong");
            var script = ScriptFactory().WithBlock(door).Boot();
            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            int checks = 0;
            catalogue.Monitor(door, block => ++checks, (block, value) => { });
            catalogue.Run();
            int beforeRemoval = checks;
            catalogue.RemoveBlock(door);
            catalogue.RemoveBlock(door);
            catalogue.Run();
            catalogue.RunHook(door, "changed");
            script.RunToIdle();
            Assert.That(checks, Is.EqualTo(beforeRemoval));
            Assert.That(catalogue.TerminalBlocks, Does.Not.Contain(door));
            Assert.That(catalogue.BlockConfigs.ContainsKey(door), Is.False);
            Assert.That(catalogue.BlockStates.ContainsKey(door.EntityId), Is.False);
            Assert.That(catalogue.GetBlocksByName<IMyDoor>("#removed"), Is.Empty);
            Assert.That(script.Mother.Name, Is.Not.EqualTo("Wrong"));
        }

        [Test]
        public void ExternalConfigurationRefreshUsesExistingChangeEventsAndRejectsUnknownBlocks()
        {
            var door = TerminalBlockFactory.Create<IMyDoor>(customName: "Known");
            var script = ScriptFactory().WithBlock(door).Boot();
            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            script.ClearEventEmissions();
            door.CustomData = "[general]\ntags=updated";
            catalogue.RefreshBlockConfiguration(door);
            Assert.That(catalogue.GetBlocksByName<IMyDoor>("#updated"), Is.EqualTo(new[] { door }));
            script.AssertEventEmitted<BlockConfigChangedEvent>(1);
            catalogue.RefreshBlockConfiguration(door);
            script.AssertEventEmitted<BlockConfigChangedEvent>(1);
            var unknown = TerminalBlockFactory.Create<IMyDoor>(customName: "Unknown");
            Assert.Throws<ArgumentException>(() => catalogue.RefreshBlockConfiguration(unknown));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Configuration_Defaults_Tags_And_Hooks_Load_On_Refresh_And_Construct_Registration(bool refreshConstruct)
        {
            var door = TerminalBlockFactory.Create<IMyDoor>(
                customName: "Hangar Door",
                customData: refreshConstruct ? "" : "[general]\ntags=original");
            var builder = ScriptFactory();

            if (!refreshConstruct)
                builder.WithBlock(door);

            var script = builder.Boot();
            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            var defaults = script.Mother.GetModule<Configuration>().BlockConfigDefaults;
            defaults["general.tags"] = "default";
            defaults["hooks.changed"] = "rename DefaultHook";
            door.CustomData = "";

            if (refreshConstruct)
            {
                script.WithBlock(door);
                catalogue.RefreshConstruct();
                script.Clock.RunToIdle(50);
            }
            else
            {
                for (int i = 0; i < 60 && door.CustomData == ""; i++)
                    script.Run();
            }

            Assert.That(door.CustomData, Does.Contain("tags=default"));
            Assert.That(catalogue.GetBlockConfiguration(door).Get("hooks", "changed").ToString(),
                Is.EqualTo("rename DefaultHook"));
            Assert.That(catalogue.GetBlocksByName<IMyDoor>("#default"), Is.EqualTo(new[] { door }));

            catalogue.RunHook(door, "changed");
            script.RunToIdle();

            Assert.That(script.Mother.Name, Is.EqualTo("DefaultHook"));
        }

        [Test]
        public void A_Block_Added_While_Working_Stores_Its_Configuration_Without_Reporting_A_Change()
        {
            var script = ScriptFactory().Boot();
            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            var door = TerminalBlockFactory.Create<IMyDoor>(customName: "Cargo Door", customData: "[general]\ntags=cargo");

            script.ClearEventEmissions();
            script.WithBlock(door);
            catalogue.RefreshConstruct();
            script.Clock.RunToIdle(50);

            Assert.That(catalogue.BlockConfigs.ContainsKey(door), Is.True);
            Assert.That(catalogue.BlockConfigs[door].Get("general", "tags").ToString(), Is.EqualTo("cargo"));
            Assert.That(catalogue.GetBlocksByName<IMyDoor>("#cargo"), Is.EqualTo(new[] { door }));
            script.AssertEventEmitted<BlockConfigChangedEvent>(0);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Config_Refresh_Stores_Ini_Then_Emits_Events_Before_Loading_Tags_And_Hooks(bool programmableBlock)
        {
            var door = TerminalBlockFactory.Create<IMyDoor>(customName: "Hangar Door");
            var script = ScriptFactory().OnNetwork().WithBlock(door).Boot();
            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            IMyTerminalBlock block = door;

            if (programmableBlock)
                block = script.Mother.ProgrammableBlock;

            var events = new List<Type>();
            var storedTags = new List<string>();
            var tagsLoaded = new List<bool>();
            var observer = new ConfigChangeObserver(script.Mother, (e, data) =>
            {
                if (!ReferenceEquals(data, block))
                    return;

                events.Add(e.GetType());
                storedTags.Add(catalogue.BlockConfigs[block].Get("general", "tags").ToString());
                tagsLoaded.Add(catalogue.GetBlocksByName<IMyTerminalBlock>("#updated").Contains(block));
            });
            var bus = script.Mother.GetModule<EventBus>();

            bus.Subscribe<BlockConfigChangedEvent>(observer);
            bus.Subscribe<SystemConfigChangedEvent>(observer);
            script.ClearEventEmissions();

            block.CustomData = new CustomDataComposer()
                .With("general", "tags", "updated")
                .With("hooks", "changed", "rename UpdatedHook")
                .Build();

            for (int i = 0; i < 60 && events.Count == 0; i++)
                script.Run();

            Assert.That(events, Is.EqualTo(programmableBlock
                ? new[] { typeof(BlockConfigChangedEvent), typeof(SystemConfigChangedEvent) }
                : new[] { typeof(BlockConfigChangedEvent) }));
            Assert.That(storedTags, Is.All.EqualTo("updated"));
            Assert.That(tagsLoaded, Is.All.False);
            Assert.That(catalogue.GetBlocksByName<IMyTerminalBlock>("#updated"), Contains.Item(block));
            Assert.That(script.Mother.GetModule<Log>().Records,
                Has.Some.Contains("Config changed: " + block.CustomName));

            catalogue.RunHook(block, "changed");
            script.RunToIdle();

            Assert.That(script.Mother.Name, Is.EqualTo("UpdatedHook"));
        }

        [Test]
        public void Monitor_Reads_State_Once_Per_Check_And_Reports_A_Change_With_The_Previous_State()
        {
            var door = TerminalBlockFactory.Create<IMyDoor>();
            var script = ScriptFactory()
                .WithBlock(door)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            var state = DoorStatus.Open;
            var reads = 0;
            var changes = new List<string>();

            catalogue.Monitor(door, b => { reads++; return state; },
                (b, now) => changes.Add($"{catalogue.BlockStates[b.EntityId]}>{now}"));
            reads = 0;

            catalogue.Run();

            state = DoorStatus.Closed;

            catalogue.Run();
            catalogue.Run();

            Assert.That(changes, Is.EqualTo(new[] { "Open>Closed" }));
            Assert.That(reads, Is.EqualTo(3));
        }

        [Test]
        public void Monitor_With_Preserved_State_Reports_A_Change_Made_Before_Registering_Again()
        {
            var door = TerminalBlockFactory.Create<IMyDoor>();
            var script = ScriptFactory()
                .WithBlock(door)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            var state = DoorStatus.Open;
            var changes = new List<object>();
            Action<IMyTerminalBlock, object> handle = (b, now) => changes.Add(now);

            catalogue.Monitor(door, b => state, handle);
            state = DoorStatus.Closed;
            catalogue.Monitor(door, b => state, handle, preserveState: true);
            catalogue.Run();

            Assert.That(changes, Is.EqualTo(new object[] { DoorStatus.Closed }));
        }

        [Test]
        public void SetBlockWithTag_Adds_Tag_Targeting_And_Updates_Block_Configuration()
        {
            var door = TerminalBlockFactory.Create<IMyDoor>();
            var script = ScriptFactory()
                .WithBlock(door)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            var taggedBlock = catalogue.SetBlockWithTag(door, "airlock");
            var blockConfig = catalogue.GetBlockConfiguration(door);

            Assert.That(taggedBlock, Is.SameAs(door));
            Assert.That(catalogue.GetBlocksByName<IMyDoor>("#airlock"), Is.EqualTo(new[] { door }));
            Assert.That(blockConfig.Get("general", "tags").ToString(), Is.EqualTo("airlock"));
        }

        [Test]
        public void GetBlocks_Returns_Filtered_Construct_Blocks_Of_A_Given_Type()
        {
            var primaryBattery = TerminalBlockFactory.Create<IMyBatteryBlock>(customName: "Primary Battery");
            var auxBattery = TerminalBlockFactory.Create<IMyBatteryBlock>();
            var door = TerminalBlockFactory.Create<IMyDoor>();

            var script = ScriptFactory()
                .WithBlocks(primaryBattery, auxBattery, door)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            var filteredBlocks = catalogue.GetBlocks<IMyBatteryBlock>(block => block.CustomName.Contains("Primary"));

            Assert.That(filteredBlocks, Is.EqualTo(new[] { primaryBattery }));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Primary Battery"), Is.EqualTo(new[] { primaryBattery }));
        }

        [Test]
        public void GetBlocks_Returns_All_Construct_Blocks_When_Booted_On_A_Two_Grid_Mechanical_Construct()
        {
            var primaryBattery = TerminalBlockFactory.Create<IMyBatteryBlock>(customName: "Primary Battery");
            var cargoBattery = TerminalBlockFactory.Create<IMyBatteryBlock>();

            var script = ScriptFactory().Create();
            var primaryGrid = script.PrimaryGrid;
            var cargoGrid = script.CreateGrid();

            script.ConnectGrids(primaryGrid, cargoGrid);
            script.WithBlock(primaryBattery, primaryGrid);
            script.WithBlock(cargoBattery, cargoGrid);
            script.Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            var batteries = catalogue.GetBlocks<IMyBatteryBlock>();

            Assert.That(
                catalogue.ConstructGridIds,
                Is.EquivalentTo(new[] { primaryGrid.EntityId, cargoGrid.EntityId }));
            Assert.That(batteries, Is.EquivalentTo(new[] { primaryBattery, cargoBattery }));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Primary Battery"), Is.EqualTo(new[] { primaryBattery }));
        }

        [Test]
        public void GetBlocksByName_Returns_Block_Groups_When_Booted_On_A_Two_Grid_Mechanical_Construct()
        {
            var leftDoor = TerminalBlockFactory.Create<IMyDoor>(customName: "Left Door");
            var rightDoor = TerminalBlockFactory.Create<IMyDoor>(customName: "Right Door");

            var script = ScriptFactory().Create();
            var primaryGrid = script.PrimaryGrid;
            var airlockGrid = script.CreateGrid();

            script.ConnectGrids(primaryGrid, airlockGrid);
            script.WithBlock(leftDoor, primaryGrid);
            script.WithBlock(rightDoor, airlockGrid);
            script.WithBlockGroup("Airlocks", leftDoor, rightDoor);
            script.Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            Assert.That(
                catalogue.ConstructGridIds,
                Is.EquivalentTo(new[] { primaryGrid.EntityId, airlockGrid.EntityId }));

            Assert.That(
                catalogue.GetBlocksByName<IMyDoor>("Airlocks").Select(block => block.CustomName).ToList(),
                Is.EquivalentTo(new[] { "Left Door", "Right Door" }));
        }

        [Test]
        public void GetBlockConfiguration_Returns_An_Empty_Ini_For_An_Untracked_Block()
        {
            var script = ScriptFactory().Boot();
            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            var untrackedDoor = TerminalBlockFactory.Create<IMyDoor>(customName: "Loose Door");

            Assert.That(catalogue.GetBlockConfiguration(untrackedDoor).ToString(), Is.EqualTo(string.Empty));
        }

        [Test]
        public void GetBlockConfiguration_Loads_Block_Custom_Data_And_Tags_On_Boot()
        {
            var door = TerminalBlockFactory.Create<IMyDoor>(customName: "Hangar Door");

            door.CustomData = new CustomDataComposer()
                .With("general", "tags", "airlock")
                .With("commands", "startEngine", "block/on MainThrusters")
                .Build();

            var script = ScriptFactory()
                .WithBlock(door)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            var blockConfig = catalogue.GetBlockConfiguration(door);

            Assert.That(blockConfig.Get("commands", "startEngine").ToString(), Is.EqualTo("block/on MainThrusters"));
            Assert.That(blockConfig.Get("general", "tags").ToString(), Is.EqualTo("airlock"));
            Assert.That(catalogue.GetBlocksByName<IMyDoor>("#airlock"), Is.EqualTo(new[] { door }));
        }

        [Test]
        public void GetBlocksByName_Resolves_Each_Block_Tag_Individually_When_Multiple_Tags_Are_Configured()
        {
            var door = TerminalBlockFactory.Create<IMyDoor>(customName: "Hangar Door");

            door.CustomData = new CustomDataComposer()
                .With("general", "tags", "airlock, hangar, cargo")
                .Build();

            var script = ScriptFactory()
                .WithBlock(door)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            Assert.That(catalogue.GetBlocksByName<IMyDoor>("#airlock"), Is.EqualTo(new[] { door }));
            Assert.That(catalogue.GetBlocksByName<IMyDoor>("#hangar"), Is.EqualTo(new[] { door }));
            Assert.That(catalogue.GetBlocksByName<IMyDoor>("#cargo"), Is.EqualTo(new[] { door }));
        }

        [Test]
        public void HandleEvent_For_ConnectorLocked_Preserves_Block_Group_Targeting_Configured_At_Boot()
        {
            var leftDoor = TerminalBlockFactory.Create<IMyDoor>(customName: "Left Door");
            var rightDoor = TerminalBlockFactory.Create<IMyDoor>(customName: "Right Door");

            var script = ScriptFactory()
                .WithBlocks(leftDoor, rightDoor)
                .WithBlockGroup("Airlocks", leftDoor, rightDoor)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            Assert.That(
                catalogue.GetBlocksByName<IMyDoor>("Airlocks").Select(block => block.CustomName).ToList(),
                Is.EquivalentTo(new[] { "Left Door", "Right Door" }));

            catalogue.HandleEvent(new ConnectorLockedEvent(), null);

            Assert.That(
                catalogue.GetBlocksByName<IMyDoor>("Airlocks").Select(block => block.CustomName).ToList(),
                Is.EquivalentTo(new[] { "Left Door", "Right Door" }));
        }

        [Test]
        public void LoadBlockGroups_Reloads_Block_Groups_Added_After_Boot()
        {
            var leftDoor = TerminalBlockFactory.Create<IMyDoor>(customName: "Left Door");
            var rightDoor = TerminalBlockFactory.Create<IMyDoor>(customName: "Right Door");

            var script = ScriptFactory()
                .WithBlocks(leftDoor, rightDoor)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            script.WithBlockGroup("Airlocks", leftDoor, rightDoor);

            // The terminal system has a new block group, but Mother is still unaware of it
            Assert.That(catalogue.GetBlocksByName<IMyDoor>("Airlocks"), Is.Empty);
            // so we reload our block groups from the grid terminal system
            catalogue.LoadBlockGroups();

            Assert.That(
                catalogue.GetBlocksByName<IMyDoor>("Airlocks").Select(block => block.CustomName).ToList(),
                Is.EquivalentTo(new[] { "Left Door", "Right Door" }));
        }

        [Test]
        public void OnMechanicalBlockAttached_Adds_Newly_Connected_Grid_Blocks_To_The_Construct()
        {
            var script = ScriptFactory().Boot();
            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            var cargoGrid = script.CreateGrid();
            var battery = TerminalBlockFactory.Create<IMyBatteryBlock>(customName: "Cargo Battery");
            script.ConnectGrids(script.PrimaryGrid, cargoGrid);
            script.WithBlock(battery, cargoGrid);

            Assert.That(catalogue.ConstructGridIds, Does.Not.Contain(cargoGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Cargo Battery"), Is.Empty);

            catalogue.OnMechanicalBlockAttached(cargoGrid);
            script.Clock.RunToIdle(50);

            Assert.That(catalogue.ConstructGridIds, Contains.Item(cargoGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Cargo Battery"), Has.Count.EqualTo(1));

            script.AssertEventEmitted<ConstructRefreshedEvent>();
        }

        [Test]
        public void OnMechanicalBlockDetached_Prunes_Disconnected_Grid_Blocks_From_The_Construct()
        {
            var battery = TerminalBlockFactory.Create<IMyBatteryBlock>(customName: "Cargo Battery");

            var script = ScriptFactory().Create();
            var primaryGrid = script.PrimaryGrid;
            var cargoGrid = script.CreateGrid();

            script.ConnectGrids(primaryGrid, cargoGrid);
            script.WithBlock(battery, cargoGrid);
            script.Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            Assert.That(catalogue.ConstructGridIds, Contains.Item(cargoGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Cargo Battery"), Has.Count.EqualTo(1));

            script.DetachGrid(cargoGrid);
            catalogue.OnMechanicalBlockDetached();
            script.Clock.RunToIdle(50);

            Assert.That(catalogue.ConstructGridIds, Does.Not.Contain(cargoGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Cargo Battery"), Is.Empty);
        }

        [Test]
        public void RefreshConstruct_Prunes_Disconnected_Grid_And_Emits_ConstructRefreshedEvent()
        {
            var battery = TerminalBlockFactory.Create<IMyBatteryBlock>(customName: "Cargo Battery");

            var script = ScriptFactory().Create();
            var primaryGrid = script.PrimaryGrid;
            var cargoGrid = script.CreateGrid();
            script.ConnectGrids(primaryGrid, cargoGrid);
            script.WithBlock(battery, cargoGrid);
            script.Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            Assert.That(catalogue.ConstructGridIds, Contains.Item(cargoGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Cargo Battery"), Has.Count.EqualTo(1));

            script.DetachGrid(cargoGrid);

            catalogue.RefreshConstruct();

            script.Clock.RunToIdle();

            Assert.That(catalogue.ConstructGridIds, Does.Not.Contain(cargoGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Cargo Battery"), Is.Empty);
            script.AssertEventEmitted<ConstructRefreshedEvent>();
        }

        [Test]
        public void RefreshConstruct_Adds_New_Connected_Grid_And_Emits_ConstructRefreshedEvent()
        {
            var script = ScriptFactory().Boot();
            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            var scoutGrid = script.CreateGrid();
            var reactor = TerminalBlockFactory.Create<IMyReactor>(customName: "Scout Reactor");

            script.ConnectGrids(script.PrimaryGrid, scoutGrid);
            script.WithBlock(reactor, scoutGrid);

            Assert.That(catalogue.GetBlocksByName<IMyReactor>("Scout Reactor"), Is.Empty);

            catalogue.RefreshConstruct();
            script.Clock.RunToIdle(50);

            Assert.That(catalogue.ConstructGridIds, Contains.Item(scoutGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyReactor>("Scout Reactor"), Has.Count.EqualTo(1));
            script.AssertEventEmitted<ConstructRefreshedEvent>();
        }

        [Test]
        public void RunHook_Executes_A_Command_From_Block_Custom_Data_Hooks()
        {
            var door = TerminalBlockFactory.Create<IMyDoor>();

            door.CustomData = new CustomDataComposer()
                .With("hooks", "opened", "rename HangarOpen")
                .Build();

            var script = ScriptFactory()
                .WithBlock(door)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            catalogue.RunHook(door, "opened");
            script.RunToIdle();

            script.AssertCommandExecuted("rename");
            Assert.That(script.Mother.Name, Is.EqualTo("HangarOpen"));
        }

        [Test]
        public void HandleEvent_For_MergeBlockLocked_Refreshes_Construct_And_Emits_ConstructRefreshedEvent()
        {
            var script = ScriptFactory().Boot();
            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            var scoutGrid = script.CreateGrid();
            var reactor = TerminalBlockFactory.Create<IMyReactor>(customName: "Scout Reactor");

            script.ConnectGrids(script.PrimaryGrid, scoutGrid);
            script.WithBlock(reactor, scoutGrid);

            Assert.That(catalogue.GetBlocksByName<IMyReactor>("Scout Reactor"), Is.Empty);

            catalogue.HandleEvent(new MergeBlockLockedEvent(), null);
            script.RunToIdle();

            Assert.That(catalogue.ConstructGridIds, Contains.Item(scoutGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyReactor>("Scout Reactor"), Has.Count.EqualTo(1));

            script.AssertEventEmitted<ConstructRefreshedEvent>();
        }

        [Test]
        public void Refresh_Detects_A_Config_Change_On_A_Block_Beyond_The_First_Batch()
        {
            var doors = Enumerable.Range(0, 250)
                .Select(i => TerminalBlockFactory.Create<IMyDoor>(customName: $"Door {i}"))
                .ToList();

            var script = ScriptFactory().WithBlocks(doors.ToArray()).Boot();

            doors.Last().CustomData = new CustomDataComposer()
                .With("general", "tags", "late")
                .Build();

            int runs = RunUntilBlockConfigChanged(script, 60);

            Assert.That(runs, Is.LessThan(60));
        }

        [Test]
        public void Refresh_Spreads_A_Pass_Over_Several_Cycles_When_The_Cycle_Is_Over_Budget()
        {
            var doors = Enumerable.Range(0, 30)
                .Select(i => TerminalBlockFactory.Create<IMyDoor>(customName: $"Door {i}"))
                .ToList();

            var script = ScriptFactory().WithBlocks(doors.ToArray()).Boot();
            var runtime = (FakeGridProgramRuntimeInfo)script.Program.Runtime;

            // Over budget, the refresh reads one block per cycle.
            runtime.CurrentInstructionCount = runtime.MaxInstructionCount;

            doors.Last().CustomData = new CustomDataComposer()
                .With("general", "tags", "late")
                .Build();

            int runs = RunUntilBlockConfigChanged(script, 200);

            Assert.That(runs, Is.InRange(25, 199));
        }

        static int RunUntilBlockConfigChanged(Script<CoreTestProgram> script, int maxRuns)
        {
            var bus = script.Mother.GetModule<EventBus>();
            int runs = 0;

            while (runs < maxRuns && !bus.Emissions.Any(e => e.Event is BlockConfigChangedEvent))
            {
                script.Run();
                runs++;
            }

            return runs;
        }

        [Test]
        public void HandleEvent_For_SystemConfigChanged_Reloads_Programmable_Block_Hooks()
        {
            var door = TerminalBlockFactory.Create<IMyDoor>(customName: "Hangar Door");

            var script = ScriptFactory()
                .WithBlock(door)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            var configuration = script.Mother.GetModule<Configuration>();

            configuration.Ini.Set("hooks", "\"Hangar Door\".opened", "rename HangarConfigured");

            catalogue.HandleEvent(new SystemConfigChangedEvent(), null);
            catalogue.RunHook(door, "opened");
            script.RunToIdle();

            script.AssertCommandExecuted("rename");
            Assert.That(script.Mother.Name, Is.EqualTo("HangarConfigured"));
        }
    }
}
