using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using BepInEx.Logging;

namespace CoreLibrary
{

    public static class EliteSpawnHelper
    {
        private static ManualLogSource Logger => Plugin.Logger;
        
        // Cached reflection data
        private static Type _gameManagerType = null;
        private static PropertyInfo _gameManagerInstanceProp = null;
        private static FieldInfo _elitePrefabField = null;
        private static FieldInfo _runnerField = null;
        private static PropertyInfo _localPlayerProp = null;
        private static MethodInfo _spawnMethod = null;
        private static bool _spawnReflectionCached = false;

        /// <param name="position">World position to spawn the elite</param>
        /// <param name="eliteIndex">Optional: specific elite index to spawn (default: random)</param>
        /// <returns>True if spawn was successful</returns>
        public static bool SpawnEliteAtPosition(Vector3 position, int eliteIndex = -1)
        {
            try
            {
                // Cache reflection data on first call
                if (!_spawnReflectionCached)
                {
                    CacheSpawnReflectionData();
                }

                if (_gameManagerType == null || _gameManagerInstanceProp == null || _elitePrefabField == null)
                {
                    Logger.LogError("[EliteSpawn] Reflection cache failed - cannot spawn elite");
                    return false;
                }

                // Get GameManager instance
                var gameManagerInstance = _gameManagerInstanceProp.GetValue(null);
                if (gameManagerInstance == null)
                {
                    Logger.LogError("[EliteSpawn] GameManager.Instance is null!");
                    return false;
                }

                // Get elite prefab list
                var elitePrefabList = _elitePrefabField.GetValue(gameManagerInstance) as System.Collections.IList;
                if (elitePrefabList == null || elitePrefabList.Count == 0)
                {
                    Logger.LogError("[EliteSpawn] Elite prefab list is null or empty!");
                    return false;
                }

                // Choose elite type
                int chosenEliteIndex = eliteIndex >= 0 && eliteIndex < elitePrefabList.Count
                    ? eliteIndex
                    : UnityEngine.Random.Range(0, elitePrefabList.Count);
                    
                var elitePrefab = elitePrefabList[chosenEliteIndex];
                Logger.LogInfo($"[EliteSpawn] Spawning elite type {chosenEliteIndex} from {elitePrefabList.Count} available types at {position}");

                // Get Fusion runner
                var photonNetworking = NetworkHelper.GetPhotonNetworking();
                if (photonNetworking == null)
                {
                    Logger.LogError("[EliteSpawn] Photon networking is null!");
                    return false;
                }

                var runner = _runnerField.GetValue(photonNetworking);
                if (runner == null)
                {
                    Logger.LogError("[EliteSpawn] Runner is null!");
                    return false;
                }

                var localPlayer = _localPlayerProp.GetValue(runner);

                // Build spawn parameters based on method signature
                var paramCount = _spawnMethod.GetParameters().Length;
                object[] spawnParams;

                if (paramCount == 6)
                {
                    spawnParams = new object[] {
                        elitePrefab,         // NetworkPrefabRef
                        position,            // Vector3 position
                        Quaternion.identity, // Quaternion rotation
                        localPlayer,         // PlayerRef inputAuthority
                        null,                // OnBeforeSpawned callback
                        null                 // Additional nullable parameter
                    };
                }
                else if (paramCount == 4)
                {
                    spawnParams = new object[] {
                        elitePrefab,
                        position,
                        Quaternion.identity,
                        localPlayer
                    };
                }
                else
                {
                    Logger.LogError($"[EliteSpawn] Unexpected parameter count: {paramCount}");
                    return false;
                }

                // Spawn the elite
                var spawnedObject = _spawnMethod.Invoke(runner, spawnParams);

                if (spawnedObject != null)
                {
                    Logger.LogInfo($"[EliteSpawn] Successfully spawned elite at {position}!");
                    return true;
                }
                else
                {
                    Logger.LogError("[EliteSpawn] Spawn returned null!");
                    return false;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"[EliteSpawn] Exception: {ex.Message}");
                Logger.LogError($"[EliteSpawn] Stack trace: {ex.StackTrace}");
                return false;
            }
        }

        /// <summary>
        /// Gets the number of available elite types
        /// </summary>
        public static int GetEliteTypeCount()
        {
            try
            {
                if (!_spawnReflectionCached)
                {
                    CacheSpawnReflectionData();
                }

                if (_gameManagerType == null || _gameManagerInstanceProp == null || _elitePrefabField == null)
                {
                    return 0;
                }

                var gameManagerInstance = _gameManagerInstanceProp.GetValue(null);
                if (gameManagerInstance == null)
                {
                    return 0;
                }

                var elitePrefabList = _elitePrefabField.GetValue(gameManagerInstance) as System.Collections.IList;
                return elitePrefabList?.Count ?? 0;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Caches reflection data for elite spawning on first use
        /// </summary>
        private static void CacheSpawnReflectionData()
        {
            try
            {
                Logger.LogInfo("[EliteSpawn] Caching reflection data (one-time setup)...");

                // Cache GameManager type and instance property
                _gameManagerType = Type.GetType("GameManager, Assembly-CSharp");
                if (_gameManagerType == null)
                {
                    Logger.LogError("[EliteSpawn] Could not find GameManager type!");
                    return;
                }

                _gameManagerInstanceProp = _gameManagerType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                if (_gameManagerInstanceProp == null)
                {
                    Logger.LogError("[EliteSpawn] Could not find Instance property!");
                    return;
                }

                // Cache elite prefab field
                _elitePrefabField = _gameManagerType.GetField("_arrElitePrefab", BindingFlags.Public | BindingFlags.Instance);
                if (_elitePrefabField == null)
                {
                    Logger.LogError("[EliteSpawn] Could not find _arrElitePrefab field!");
                    return;
                }

                // Cache runner field from PhotonNetworking
                var photonNetworking = NetworkHelper.GetPhotonNetworking();
                if (photonNetworking == null)
                {
                    Logger.LogError("[EliteSpawn] Photon networking is null during cache!");
                    return;
                }

                var photonNetworkingType = photonNetworking.GetType();
                _runnerField = photonNetworkingType.GetField("_runner", BindingFlags.Public | BindingFlags.Instance);
                if (_runnerField == null)
                {
                    Logger.LogError("[EliteSpawn] Could not find _runner field!");
                    return;
                }

                // Get runner instance to cache its properties/methods
                var runner = _runnerField.GetValue(photonNetworking);
                if (runner == null)
                {
                    Logger.LogError("[EliteSpawn] Runner is null during cache!");
                    return;
                }

                var runnerType = runner.GetType();

                // Cache LocalPlayer property
                _localPlayerProp = runnerType.GetProperty("LocalPlayer");
                if (_localPlayerProp == null)
                {
                    Logger.LogError("[EliteSpawn] Could not find LocalPlayer property!");
                    return;
                }

                // Cache Spawn method - try the known signature first
                var allSpawnMethods = runnerType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .Where(m => m.Name == "Spawn").ToArray();

                // Try to find the specific 6-parameter method we know works
                _spawnMethod = allSpawnMethods.FirstOrDefault(m =>
                {
                    var parameters = m.GetParameters();
                    return parameters.Length == 6 &&
                           parameters[0].ParameterType.Name.Contains("NetworkPrefabRef") &&
                           parameters[1].ParameterType.Name.Contains("Nullable") &&
                           parameters[2].ParameterType.Name.Contains("Nullable") &&
                           parameters[3].ParameterType.Name.Contains("Nullable") &&
                           parameters[4].ParameterType.Name.Contains("OnBeforeSpawned") &&
                           parameters[5].ParameterType.Name.Contains("Nullable");
                });

                // Fallback: Find any Spawn method with NetworkPrefabRef as first parameter
                if (_spawnMethod == null)
                {
                    Logger.LogWarning("[EliteSpawn] Specific 6-param method not found, searching for alternative...");
                    _spawnMethod = allSpawnMethods.FirstOrDefault(m =>
                    {
                        var parameters = m.GetParameters();
                        return parameters.Length >= 4 &&
                               parameters[0].ParameterType.Name.Contains("NetworkPrefabRef");
                    });
                }

                if (_spawnMethod == null)
                {
                    Logger.LogError("[EliteSpawn] Could not find suitable Spawn method!");
                    return;
                }

                Logger.LogInfo($"[EliteSpawn] Using Spawn method with {_spawnMethod.GetParameters().Length} parameters");

                _spawnReflectionCached = true;
                Logger.LogInfo("[EliteSpawn] Reflection data cached successfully!");
            }
            catch (Exception ex)
            {
                Logger.LogError($"[EliteSpawn] Failed to cache reflection data: {ex.Message}");
            }
        }

        /// <summary>
        /// Reset the reflection cache (useful for debugging)
        /// </summary>
        public static void ResetCache()
        {
            _spawnReflectionCached = false;
            _gameManagerType = null;
            _gameManagerInstanceProp = null;
            _elitePrefabField = null;
            _runnerField = null;
            _localPlayerProp = null;
            _spawnMethod = null;
            Logger.LogInfo("[EliteSpawn] Cache reset");
        }
    }
}
