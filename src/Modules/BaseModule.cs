using Sandbox.ModAPI.Ingame;
using System;
using System.Collections.Generic;

namespace IngameScript
{
    /// <summary>
    /// This class acts as a base for all Core Modules.  It exposes several capabilities 
    /// that are useful across multiple Core Modules, simplifying access.
    /// </summary>
    public abstract class BaseModule : IModule
    {
        /// <summary>
        /// The Mother instance.
        /// </summary>
        public Mother Mother;

        /// <summary>
        /// The list of commands for this module.
        /// </summary>
        public List<IModuleCommand> Commands = new List<IModuleCommand>();

        /// <summary>
        ///  Constructor.
        /// </summary>
        /// <param name="mother"></param>
        public BaseModule(Mother mother)
        {
            Mother = mother;
        }

        /// <summary>
        /// Find the first script on the construct whose registered names include 
        /// <paramref name="name"/>, ie. in <see cref="CommandBus.ConstructCommands"/>.
        /// </summary>
        /// <param name="scripts">Names registered by each script, keyed by script id.</param>
        /// <param name="name"></param>
        /// <returns>The script id, or 0 if none has the name.</returns>
        public static long FindOwner(Dictionary<long, HashSet<string>> scripts, string name)
        {
            foreach (var entry in scripts)
                if (entry.Value.Contains(name))
                    return entry.Key;

            return 0;
        }

        /// <summary>
        /// Run the module every program cycle.  If you wish to run processes at 
        /// a different frequency, schedule them within the Boot() method.
        /// This method should be overridden by an implementation.
        /// </summary>
        public virtual void Run() { }

        /// <summary>
        /// Boot the module. Core Modules are booted before Extension Modules.
        /// This method should be overridden by an implementation.
        /// </summary>
        public virtual void Boot() { }

        /// <summary>
        /// Boot the module as a coroutine.
        /// </summary>
        /// <returns></returns>
        public virtual IEnumerator<double> BootCoroutine()
        {
            Boot();

            // Allow the coroutine to yield control back to the main loop
            yield return 0.0; 
        }

        /// <summary>
        /// Handle events that are sent to the module.  You should subscribe 
        /// to events in the Boot() method so that they are handled here. 
        /// This method should be overridden by an implementation.
        /// </summary>
        /// <param name="e"></param>
        /// <param name="eventData"></param>
        public virtual void HandleEvent(IEvent e, object eventData) { }

        /// <summary>
        /// Get the name of module.
        /// </summary>
        /// <returns></returns>
        public virtual string GetModuleName() => $"{GetType()}";

        /// <summary>
        /// Register a command with this module.
        /// </summary>
        /// <param name="command"></param>
        public virtual void RegisterCommand(IModuleCommand command)
        {
            Commands.Add(command);
        }

        /// <summary>
        /// Register a command whose behaviour is a lambda closing over the module.
        /// </summary>
        /// <param name="name">The command name, ie. view/up.</param>
        /// <param name="minArgs">Fewer arguments than this are answered with <paramref name="usage"/> and the lambda is not called.</param>
        /// <param name="run">Runs the command and returns the response text.</param>
        /// <param name="usage">Response for too few arguments. Defaults to <see cref="CommandBus.Messages.NoArgumentsProvided"/>.</param>
        public void RegisterCommand(string name, int minArgs, Func<TerminalCommand, string> run, string usage = null)
        {
            RegisterCommand(new LambdaCommand(name, minArgs, run, usage));
        }

        /// <summary>
        /// Register a command that applies an action to all blocks of type T 
        /// matching the name argument.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="name">The command name, ie. door/open.</param>
        /// <param name="action">Applied to each matching block.</param>
        /// <param name="message">Format string for the success response; {0} is the block name.</param>
        public void RegisterBlockCommand<T>(string name, Action<T> action, string message) where T : class, IMyTerminalBlock
        {
            RegisterCommand(new BlockCommand<T>(this, name, action, message));
        }

        /// <summary>
        /// Start a group of registrations for block type T, ie. 
        /// <c>Block&lt;IMyDoor&gt;("door").Command("open", Open, "Opened {0}").Flag(...)</c>.
        /// </summary>
        /// <typeparam name="T">The block type the group targets.</typeparam>
        /// <param name="prefix">Prepended to command names with a slash, ie. door. Empty for none.</param>
        /// <returns>A set to chain Command, Number, Flag, Status and Hook calls on.</returns>
        public BlockSet<T> Block<T>(string prefix = "") where T : class, IMyTerminalBlock
            => new BlockSet<T>(this, prefix);
        

        /// <summary>
        /// Register a block type for ongoing state monitoring. BlockCatalogue records 
        /// each block's state; a handler reads the previous state from 
        /// <see cref="BlockCatalogue.BlockStates"/>.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="stateSelector">Reads the current state from a block of type T.</param>
        /// <param name="stateHandler">Called when the state of a monitored block changes.</param>
        /// <param name="preserveState">
        /// When <c>false</c> (default, used at boot), the recorded state is always set to
        /// the block's current state. When <c>true</c> (used after a construct refresh), the
        /// recorded state of a block already known by EntityId is kept, so a change during 
        /// the refresh is reported on the next check. Always updates the block reference.
        /// </param>
        protected internal void RegisterBlockTypeForStateMonitoring<T>(
            Func<T, object> stateSelector,
            Action<IMyTerminalBlock, object> stateHandler,
            bool preserveState = false
        ) where T : class, IMyTerminalBlock
        {
            BlockCatalogue blockCatalogue = Mother.GetModule<BlockCatalogue>();

            foreach (var block in blockCatalogue.GetBlocks<T>())
                blockCatalogue.Monitor(block, b => stateSelector(b as T), stateHandler, preserveState);
        }

        /// <summary>
        /// Get a block by its name. Accessor for BlockCatalogue.GetBlockByName.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="name"></param>
        /// <returns></returns>
        public List<T> GetBlocksByName<T>(string name) where T : class, IMyTerminalBlock
            => Mother.GetModule<BlockCatalogue>().GetBlocksByName<T>(name);
        

        /// <summary>
        /// Get a module registered with Mother.
        /// Accessor for Mother.GetModule.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        public T GetModule<T>() where T : class, IModule
            => Mother.GetModule<T>();

        /// <summary>
        /// Subscribe to an event. Accessor for EventBus.Subscribe.
        /// </summary>
        /// <typeparam name="TEvent"></typeparam>
        public void Subscribe<TEvent>() where TEvent : IEvent
        {
            Mother.GetModule<EventBus>().Subscribe<TEvent>(this);
        }

        /// <summary>
        /// Emit an event. Accessor for EventBus.Emit.
        /// </summary>
        /// <param name="e"></param>
        /// <param name="eventData"></param>
        public void Emit(IEvent e, object eventData)
        {
            Mother.GetModule<EventBus>().Emit(e, eventData);
        }

        /// <summary>
        /// Emit an event of a specific type with optional event data.
        /// </summary>
        /// <typeparam name="TEvent"></typeparam>
        /// <param name="eventData"></param>
        public void Emit<TEvent>(object eventData = null) where TEvent : IEvent, new()
        {
            Emit(new TEvent(), eventData);
        }

        /// <summary>
        /// Get the commands for this module.
        /// </summary>
        /// <returns></returns>
        public List<IModuleCommand> GetCommands() => Commands;

        /// <summary>
        /// Add a route that other grids the may send requests to.
        /// Accessor for to the IntergridMessageService.Router.RegisterRoute().
        /// </summary>
        /// <param name="path"></param>
        /// <param name="route"></param>
        public void AddRoute(string path, Func<Request, Response> route)
        {
            GetModule<IntergridMessageService>().Router.RegisterRoute(path, route);
        }
    }
}
