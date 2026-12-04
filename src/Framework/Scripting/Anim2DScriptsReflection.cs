// Anim2DScriptsReflection.cs - a game's Anim2D script classes (plan M11: node, layout, converter, path effect, condition,
// action and curve scripts) and its [Anim2DTest] methods registered by reflection: for the editor (JIT, the project's DLL
// loaded while it runs, again after each build) and a game run without ahead-of-time compilation whose generated registry
// is out of date. A game compiled ahead of time (phones, the web, a published desktop app) never comes here: the builder's
// generated code registers them (RegisteredScripts.g.cs) - no reflection there.
#if !__ANDROID__ && !__IOS__
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Anim2D;
using GameEditor.Framework.Core;

namespace GameEditor.Framework.Scripting
{
    public static class Anim2DScriptsReflection
    {
        /// <summary>The name a class is registered under (and files use): its C# full name, nested classes joined by dots.</summary>
        public static string NameOf(Type t) => (t.FullName ?? t.Name).Replace('+', '.');

        /// <summary>Registers every script class and test of <paramref name="assembly"/>; the names registered.</summary>
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Only for the editor and runs that are not compiled ahead of time.")]
        [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Only for the editor and runs that are not compiled ahead of time.")]
        [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "Only for the editor and runs that are not compiled ahead of time.")]
        public static List<string> Register(Assembly assembly)
        {
            var names = new List<string>();
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = Array.FindAll(e.Types, t => t != null)!; }
            foreach (var type in types)
            {
                foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (m.GetCustomAttribute<Anim2DTestAttribute>() == null) continue;
                    var ps = m.GetParameters();
                    if (ps.Length != 1 || ps[0].ParameterType != typeof(ScriptTest) || m.ReturnType != typeof(void))
                    {
                        Logger.Error($"[Anim2D] {type.Name}.{m.Name} is not a script test: it must be static void {m.Name}(ScriptTest t).");
                        continue;
                    }
                    var test = (Action<ScriptTest>)Delegate.CreateDelegate(typeof(Action<ScriptTest>), m);
                    Scripts.RegisterTest(NameOf(type) + "." + m.Name, test);
                }
                if (type.IsAbstract || type.IsGenericTypeDefinition || !typeof(Anim2D.Script).IsAssignableFrom(type)) continue;
                if (type.GetConstructor(Type.EmptyTypes) == null) { Logger.Error($"[Anim2D] the script {type.Name} has no public constructor without parameters."); continue; }
                var captured = type;
                string name = NameOf(type);
                Scripts.Register(name, () => (Anim2D.Script)Activator.CreateInstance(captured)!);
                names.Add(name);
            }
            return names;
        }

        /// <summary>Removes the classes <see cref="Register"/> added (the editor, before it lets the DLL go).</summary>
        public static void Unregister(List<string> names) { foreach (var n in names) Scripts.Unregister(n); }
    }
}
#endif
