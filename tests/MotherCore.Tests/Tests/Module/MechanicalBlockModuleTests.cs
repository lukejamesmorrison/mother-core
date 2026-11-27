using IngameScript;
using MotherCore.Tests.Utilities;
using MotherCore.Tests.Utilities.Factories;
using NUnit.Framework;
using Sandbox.ModAPI.Ingame;
using System.Linq;

namespace MotherCore.Tests.Integration
{
    [Category(TestCategories.LayerModule)]
    public class MechanicalBlockModuleTests : TestBase
    {
        [Test]
        public void Run_When_A_Mechanical_Block_Detaches_Emits_Event_Runs_Hook_And_Prunes_The_Construct()
        {
            var cargoGrid = GridFactory.Create("Cargo Pod");
            var battery = TerminalBlockFactory.Create<IMyBatteryBlock>(customName: "Cargo Battery");

            var script = ScriptFactory().WithMother().Boot();
            var primaryGrid = script.PrimaryGrid;

            var connector = script.ConnectGrids(primaryGrid, cargoGrid);

            connector.CustomData = new CustomDataComposer()
                .With("hooks", "onDetach", "rename CarrierDetached")
                .Build();

            script
                .WithBlock(battery, cargoGrid)
                .Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            connector.Detach();
            catalogue.Run();
            script.RunToIdle();

            script.AssertEventEmitted<MechanicalBlockDetachedEvent>();
            script.AssertEventEmitted<MechanicalBlockDetachedEvent>(catalogue);
            script.AssertCommandExecuted("rename");
            Assert.That(script.Mother.Name, Is.EqualTo("CarrierDetached"));
            Assert.That(catalogue.ConstructGridIds, Does.Not.Contain(cargoGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Cargo Battery"), Is.Empty);
        }

        [Test]
        public void Run_When_A_Mechanical_Block_Attaches_Emits_Event_Runs_Hook_And_Adds_The_Grid_To_The_Construct()
        {
            var cargoGrid = GridFactory.Create("Cargo Pod");
            var battery = TerminalBlockFactory.Create<IMyBatteryBlock>(customName: "Cargo Battery");

            var script = ScriptFactory().WithMother().Boot();
            var primaryGrid = script.PrimaryGrid;

            var connection = script.ConnectGrids(primaryGrid, cargoGrid);

            connection.CustomData = new CustomDataComposer()
                .With("hooks", "onAttach", "rename CarrierAttached")
                .Build();

            script.WithBlock(battery, cargoGrid).Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            connection.Detach();
            catalogue.Run();
            script.RunToIdle();

            connection.Attach();
            catalogue.Run();
            script.RunToIdle();

            script.AssertEventEmitted<MechanicalBlockAttachedEvent>();
            script.AssertEventEmitted<MechanicalBlockAttachedEvent>(catalogue);
            script.AssertCommandExecuted("rename");
            Assert.That(script.Mother.Name, Is.EqualTo("CarrierAttached"));
            Assert.That(catalogue.ConstructGridIds, Contains.Item(cargoGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Cargo Battery"), Has.Count.EqualTo(1));
        }

        [Test]
        public void Construct_Refresh_Registers_Newly_Discovered_Mechanical_Blocks_For_State_Monitoring()
        {
            var cargoGrid = GridFactory.Create("Cargo Pod");
            var scoutGrid = GridFactory.Create("Scout Pod");

            var droneGrid = GridFactory.Create("Drone Pod");
            var droneBattery = TerminalBlockFactory.Create<IMyBatteryBlock>(customName: "Drone Battery");

            var script = ScriptFactory().WithMother().Boot();
            var primaryGrid = script.PrimaryGrid;
            script.ConnectGrids(primaryGrid, cargoGrid);
            script.Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();

            /// Attach the scout grid with a mechanical block, then attach the drone grid to the scout grid with another mechanical block. 
            var nestedConnection = script.ConnectGrids(scoutGrid, droneGrid);
            script.WithBlock(droneBattery, droneGrid);
            script.ConnectGrids(cargoGrid, scoutGrid);

            catalogue.OnMechanicalBlockAttached(scoutGrid);
            script.RunToIdle();

            /// The catalogue should discover both mechanical blocks and register them for state monitoring, resulting in the drone 
            /// battery being tracked as well. When the drone grid is detached, the catalogue should prune it from the 
            /// construct and stop tracking the battery.
            Assert.That(catalogue.ConstructGridIds, Contains.Item(scoutGrid.EntityId));
            Assert.That(catalogue.ConstructGridIds, Contains.Item(droneGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Drone Battery"), Has.Count.EqualTo(1));

            script.ClearEventEmissions();

            nestedConnection.Detach();
            catalogue.Run();
            script.RunToIdle();

            script.AssertEventEmitted<MechanicalBlockDetachedEvent>();
            Assert.That(catalogue.ConstructGridIds, Contains.Item(scoutGrid.EntityId));
            Assert.That(catalogue.ConstructGridIds, Does.Not.Contain(droneGrid.EntityId));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Drone Battery"), Is.Empty);
        }

        [Test]
        public void Attaching_A_Grid_That_Bridges_Two_Construct_Grids_Adds_Only_The_New_Grid()
        {
            var cargoGrid = GridFactory.Create("Cargo Pod");
            var scoutGrid = GridFactory.Create("Scout Pod");
            var scoutBattery = TerminalBlockFactory.Create<IMyBatteryBlock>(customName: "Scout Battery");

            var script = ScriptFactory().WithMother().Boot();
            var primaryGrid = script.PrimaryGrid;
            script.ConnectGrids(primaryGrid, cargoGrid);
            script.Boot();

            var catalogue = script.Mother.GetModule<BlockCatalogue>();
            var blocksBefore = catalogue.TerminalBlocks.Count;

            script.WithBlock(scoutBattery, scoutGrid);
            script.ConnectGrids(cargoGrid, scoutGrid);
            script.ConnectGrids(scoutGrid, primaryGrid);

            catalogue.OnMechanicalBlockAttached(scoutGrid);
            script.RunToIdle();

            Assert.That(catalogue.ConstructGridIds, Is.EquivalentTo(new[] { primaryGrid.EntityId, cargoGrid.EntityId, scoutGrid.EntityId }));
            Assert.That(catalogue.GetBlocksByName<IMyBatteryBlock>("Scout Battery"), Has.Count.EqualTo(1));
            Assert.That(catalogue.TerminalBlocks.Select(b => b.EntityId), Is.Unique);
            Assert.That(catalogue.TerminalBlocks.Count, Is.GreaterThan(blocksBefore));
        }
    }
}



