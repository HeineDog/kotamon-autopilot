// Namespaces available in every file of the mod.
global using System;
global using System.Collections.Generic;

// BepInEx loads the mod; Il2CppInterop connects it to the game's compiled code.
global using BepInEx;
global using BepInEx.Configuration;
global using BepInEx.Logging;
global using BepInEx.Unity.IL2CPP;
global using Il2CppInterop.Runtime.Attributes;

// The game's own code.
global using Project.Code.Core.Player.Controllers;
global using Project.Code.Core.Player.Movement;
global using Project.Code.Core.Saves;
global using Project.Code.Core.Services;
global using Project.Code.Gameplay.Configs;
global using Project.Code.Gameplay.Controllers;
global using Project.Code.Gameplay.Data;
global using Project.Code.Gameplay.Interactions;
global using Project.Code.Gameplay.Interactions.Pickups;
global using Project.Code.Gameplay.Player;
global using Project.Code.Gameplay.Player.Controllers;
global using Project.Code.Gameplay.Services;
global using Project.Code.Gameplay.UI.Card;
global using Project.Code.Gameplay.UI.Computer;

global using UnityEngine;
// "Object" alone would be ambiguous between System and UnityEngine.
global using UnityObject = UnityEngine.Object;
