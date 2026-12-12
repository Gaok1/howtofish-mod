using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace ArquipelagoPerdido.Util
{
    /// <summary>Atalhos de reflexao (campos privados serializados do jogo).</summary>
    internal static class R
    {
        private static readonly Dictionary<(Type, string), FieldInfo> Cache = new Dictionary<(Type, string), FieldInfo>();

        public static FieldInfo F(Type t, string name)
        {
            if (Cache.TryGetValue((t, name), out var f)) return f;
            f = AccessTools.Field(t, name);
            if (f == null) throw new MissingFieldException(t.Name, name);
            Cache[(t, name)] = f;
            return f;
        }

        public static T Get<T>(object o, string name) => (T)F(o.GetType(), name).GetValue(o);
        public static T Get<T>(Type t, object o, string name) => (T)F(t, name).GetValue(o);
        public static void Set(object o, string name, object v) => F(o.GetType(), name).SetValue(o, v);
        public static void Set(Type t, object o, string name, object v) => F(t, name).SetValue(o, v);
        public static T GetStatic<T>(Type t, string name) => (T)F(t, name).GetValue(null);
        public static void SetStatic(Type t, string name, object v) => F(t, name).SetValue(null, v);

        public static void SetProp(Type t, object o, string name, object v)
        {
            var p = AccessTools.Property(t, name);
            var setter = p?.GetSetMethod(true);
            if (setter != null) { setter.Invoke(o, new[] { v }); return; }
            // auto-propriedade: campo de apoio
            F(t, $"<{name}>k__BackingField").SetValue(o, v);
        }

        public static object Call(object o, string method, params object[] args) =>
            AccessTools.Method(o.GetType(), method).Invoke(o, args);

        public static object CallStatic(Type t, string method, params object[] args) =>
            AccessTools.Method(t, method).Invoke(null, args);
    }
}
