using System;
using System.Reflection;

namespace SwarmQueenMultiplayer.Core
{
    internal static class GameEconomy
    {
        private static readonly FieldInfo NectarNumField = ResolveNectarField();

        internal static int NectarNum
        {
            get => NectarNumField == null ? 0 : Convert.ToInt32(NectarNumField.GetValue(null));
            set
            {
                if (NectarNumField == null)
                {
                    return;
                }
                NectarNumField.SetValue(null, Convert.ChangeType(value, NectarNumField.FieldType));
            }
        }

        internal static bool IsAvailable => NectarNumField != null;

        internal static string FieldDescription =>
            NectarNumField == null ? "unresolved" : $"{NectarNumField.DeclaringType?.Name}.{NectarNumField.Name}:{NectarNumField.FieldType.Name}";

        // 2.0.0 layout (verified against Assembly-CSharp metadata):
        //   class  nectar              -> public static NectarNum   (the spendable player balance)
        //   class  EndlessWaveManager  -> public static nectar Nectar (a reference to that class, NOT a number)
        //   class  Queen_E_AI          -> public static float  Nectar (right-side / AI balance)
        // The old notes named EndlessWaveManager.NectarNum, which does not exist in this build.
        private static FieldInfo ResolveNectarField()
        {
            var assembly = typeof(Queen_E_AI).Assembly;
            foreach (var typeName in new[] { "nectar", "EndlessWaveManager", "UnitControl" })
            {
                var field = FindNumericStatic(assembly.GetType(typeName, false), "NectarNum");
                if (field != null)
                {
                    MultiplayerPlugin.Log?.LogInfo($"GameEconomy: using {typeName}.NectarNum.");
                    return field;
                }
            }

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types;
            }

            foreach (var type in types)
            {
                var field = FindNumericStatic(type, "NectarNum");
                if (field != null)
                {
                    MultiplayerPlugin.Log?.LogInfo($"GameEconomy: using {type.FullName}.NectarNum.");
                    return field;
                }
            }

            MultiplayerPlugin.Log?.LogError("GameEconomy: no static numeric NectarNum field found.");
            return null;
        }

        private static FieldInfo FindNumericStatic(Type type, string name)
        {
            if (type == null)
            {
                return null;
            }
            var field = type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            return field != null && (field.FieldType == typeof(int) || field.FieldType == typeof(float)) ? field : null;
        }
    }
}
