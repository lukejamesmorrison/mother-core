using Sandbox.Game.Entities;
using Sandbox.Game.EntityComponents;
using Sandbox.ModAPI.Ingame;
using Sandbox.ModAPI.Interfaces;
using SpaceEngineers.Game.ModAPI.Ingame;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Security.Policy;
using System.Text;
using VRage;
using VRage.Collections;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.GUI.TextPanel;
using VRage.Game.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame.Utilities;
using VRage.Game.ObjectBuilders.Definitions;
using VRageMath;
using VRageRender;
using RectangleF = VRageMath.RectangleF;

namespace IngameScript
{
    /// <summary>
    /// The Almanac manages GPS waypoints, planets and player grids
    /// to enable navigation and communication.
    /// </summary>
    public class Almanac : BaseCoreModule
    {
        /// <summary>
        /// Maximum age in seconds for grid records before they are considered stale.
        /// Grids that haven't pinged within this time will be removed.
        /// </summary>
        const double GRID_RECORD_MAX_AGE_SECONDS = 300; // 5 minutes

        /// <summary>
        /// The list of records in the Almanac.
        /// </summary>
        public List<AlmanacRecord> Records = new List<AlmanacRecord>();

        /// <summary>
        /// Constructor.
        /// </summary>
        /// <param name="mother"></param>
        public Almanac(Mother mother) : base(mother)
        {
            Mother = mother;
        }

        /// <summary>
        /// Boot the module. We load records from storage and update this grid's 
        /// record. We update our current position every second.
        /// </summary>
        public override void Boot()
        {
            // Load existing records from local storage
            LoadFromLocalStorage();
            
            var Clock = Mother.GetModule<Clock>();

            // Update our current position in the Almanac every second
            Clock.Schedule(UpdateCurrentPosition, 1);
            
            // Clean up stale records periodically (every 30 seconds)
            Clock.Schedule(RemoveStaleRecords, 30);
        }

        /// <summary>
        /// Update this grid's current position in the Almanac.
        /// </summary>
        public void UpdateCurrentPosition()
        {
            AlmanacRecord record = GetRecord($"{Mother.Id}");
            MatrixD worldMatrix = Mother.GetWorldMatrix();
            Vector3D position = worldMatrix.Translation;

            if (record == null)
            {
                record = new AlmanacRecord(
                    $"{Mother.Id}",
                    Literals.Grid,
                    position,
                    Mother.CubeGrid.Speed
                );
            }

            Vector3D? forward = (Vector3D?)worldMatrix.Forward,
                up = (Vector3D?)worldMatrix.Up;

            record.Update(position, Mother.CubeGrid.Speed, Mother.Name, Mother.SafeZone.Radius, forward, up);
            AddRecord(record);
        }

        /// <summary>
        /// Load records from local storage. This is called on boot and uses the 
        /// Programmable Blocks storage property to save data across recompiles.
        /// Validates records and skips invalid/stale ones.
        /// </summary>
        void LoadFromLocalStorage()
        {
            string serializedAlmanac = Mother.GetModule<LocalStorage>().Get(Literals.Almanac) ?? "";

            if (serializedAlmanac == "")
                return;
                
            Dictionary<string, object> recordDict;
            
            try
            {
                recordDict = Serializer.DeserializeDictionary(serializedAlmanac);
            }
            catch
            {
                // If deserialization fails, start fresh
                return;
            }

            foreach (var record in recordDict)
            {
                try
                {
                    Dictionary<string, object> recordData = (Dictionary<string, object>)record.Value;
                    AlmanacRecord loadedRecord = AlmanacRecord.CreateFromDict(recordData);
                    
                    // Validate record before adding
                    if (!IsValidRecord(loadedRecord))
                        continue;

                    // Skip stale records of this grid saved under a previous Mother.Id
                    if (loadedRecord.EntityType == Literals.Grid
                        && loadedRecord.Id != $"{Mother.Id}"
                        && loadedRecord.DisplayName == Mother.Name)
                        continue;

                    Records.Add(loadedRecord);
                }
                catch
                {
                    // Skip invalid records
                }
            }
        }

        /// <summary>
        /// Validate a record to ensure it has required fields and isn't stale.
        /// </summary>
        /// <param name="record"></param>
        /// <returns></returns>
        bool IsValidRecord(AlmanacRecord record)
        {
            if (record == null || string.IsNullOrEmpty(record.Id))
                return false;
                
            // Static destinations don't expire.
            if (record.EntityType == Literals.Waypoint || record.EntityType == Literals.Planet)
                return true;
                
            // Grid records need UnicastId for communication
            if (record.EntityType == Literals.Grid && record.UnicastId == 0)
                return false;
                
            // Check if record is too old
            if (IsRecordStale(record))
                return false;
                
            return true;
        }

        /// <summary>
        /// Check if a record is stale based on its age.
        /// </summary>
        /// <param name="record"></param>
        /// <returns></returns>
        bool IsRecordStale(AlmanacRecord record)
        {
            // Static destinations don't expire.
            if (record.EntityType == Literals.Waypoint || record.EntityType == Literals.Planet)
                return false;
                
            // Check age for grid records
            double ageSeconds = (DateTime.Now - record.UpdatedAt).TotalSeconds;

            return ageSeconds > GRID_RECORD_MAX_AGE_SECONDS;
        }

        /// <summary>
        /// Remove stale records from the Almanac. This is called periodically
        /// to clean up records that haven't been updated recently.
        /// </summary>
        void RemoveStaleRecords()
        {
            int removedCount = Records.RemoveAll(record => 
                record.Id != $"{Mother.Id}" && IsRecordStale(record)
            );
            
            if (removedCount > 0)
                Save();
        }

        /// <summary>
        /// Save the Almanac to local storage. This uses the Programmable Block's 
        /// Storage property to save the almanac records across recompiles.
        /// </summary>
        void Save()
        {
            var recordDict = new Dictionary<string, object>();

            foreach (var record in Records)
                recordDict[record.Id] = record;

            Mother.GetModule<LocalStorage>().Set(Literals.Almanac, Serializer.SerializeDictionary(recordDict));
        }

        /// <summary>
        /// Clear the Almanac records. This is used to 'reset' the Almanac.
        /// </summary>
        public void Clear()
        {
            Records.Clear();
            Save();
        }

        /// <summary>
        /// Update or create an AlmanacRecord from incoming intergrid message data.
        /// This centralizes the logic for creating records from remote grid data.
        /// </summary>
        /// <param name="recordId">The record identifier (GridId or OriginId).</param>
        /// <param name="originId">The IGC.Me of the origin (used as UnicastId).</param>
        /// <param name="name">The display name of the origin.</param>
        /// <param name="position">The position of the origin.</param>
        /// <param name="speed">The speed of the origin.</param>
        /// <param name="channels">The channels from the message.</param>
        /// <param name="isOnConstruct">Whether the origin is on this construct.</param>
        /// <returns></returns>
        public AlmanacRecord UpdateOrCreateFromMessage(
            string recordId, long originId, string name,
            Vector3D position, float speed,
            HashSet<string> channels, bool isOnConstruct,
            Vector3D? forward = null, Vector3D? up = null)
        {
            AlmanacRecord record;
            AlmanacRecord existingRecord = GetRecord(recordId);

            if (existingRecord != null)
            {
                existingRecord.Update(position, speed, name, 0, forward, up);
                existingRecord.UnicastId = originId;
                existingRecord.Channels.UnionWith(channels);
                record = existingRecord;
            }
            else
            {
                record = new AlmanacRecord(recordId, Literals.Grid, position, speed)
                {
                    UnicastId = originId,
                    DisplayName = name,
                    Channels = channels
                };

                if (forward.HasValue)
                    record.Forward = forward.Value;

                if (up.HasValue)
                    record.Up = up.Value;

                if (isOnConstruct)
                    record.IFFCode = AlmanacRecord.TransponderCode.Construct;
            }

            if (isOnConstruct)
                record.IFFCode = AlmanacRecord.TransponderCode.Construct;

            // Non-public channels indicate friendly
            if (!channels.Contains("*") && record.IFFCode == AlmanacRecord.TransponderCode.Neutral)
                record.IFFCode = AlmanacRecord.TransponderCode.Friendly;

            AddRecord(record);

            return record;
        }

        /// <summary>
        /// Get a record from the Almanac by its identifier. You may use either 
        /// the EntityId or the DisplayName.
        /// </summary>
        /// <param name="identifier"></param>
        /// <returns></returns>
        public AlmanacRecord GetRecord(string identifier)
        {
            return Records.Find(record =>
                record.Id == identifier
                || record.DisplayName == identifier
            );
        }

        /// <summary>
        /// Get a list of records by type.
        /// Types: grid, waypoint, planet
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        public List<AlmanacRecord> GetRecordsByType(string type)
            => Records.FindAll(record => record.EntityType == type);

        /// <summary>
        /// Add a record to the Almanac. If the record already exists, we 
        /// override with newer data.
        /// </summary>
        /// <param name="record"></param>
        public void AddRecord(AlmanacRecord record)
        {
            // check if the record already exists. if exists, check if new record UpdatedAt is more recent. If true, overwrite the record, else do nothing
            AlmanacRecord existingRecord = Records.Find(r => r.Id == record.Id);

            if (existingRecord == null)
                Records.Add(record);

            else
            {
                if (record.UpdatedAt > existingRecord.UpdatedAt)
                {
                    // remove old instance
                    Records.Remove(existingRecord);
                    // add new instance
                    Records.Add(record);
                }
            }

            Save();
        }
    }
}
