using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HamerSoft.Pickle.Editor.Discovery;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Discovery
{
    public class AssemblyScanningTests
    {
        [Test]
        public void ScanAssemblyMethods_InvokesCallback_ForEveryDeclaredMethod_AcrossEveryTypeInTheAssembly()
        {
            var assembly = EmitAssembly(("TypeA", new[] { "MethodOne", "MethodTwo" }), ("TypeB", new[] { "MethodThree" }));
            var seen = new List<string>();

            AssemblyScanning.ScanAssemblyMethods(assembly, new HashSet<Assembly>(), m => seen.Add(m.Name));

            CollectionAssert.AreEquivalent(new[] { "MethodOne", "MethodTwo", "MethodThree" }, seen);
        }

        [Test]
        public void ScanAssemblyMethods_ScansTheSameAssemblyOnlyOnce_WhenReusingTheSameHashSet()
        {
            var assembly = EmitAssembly(("TypeA", new[] { "MethodOne" }));
            var scanned = new HashSet<Assembly>();
            var callCount = 0;

            AssemblyScanning.ScanAssemblyMethods(assembly, scanned, _ => callCount++);
            AssemblyScanning.ScanAssemblyMethods(assembly, scanned, _ => callCount++);

            Assert.AreEqual(1, callCount);
        }

        [Test]
        public void ScanAssemblyMethods_DedupGuardIsOwnedByTheCaller_NotSharedAcrossDifferentHashSets()
        {
            // The dedup state lives in the HashSet<Assembly> the caller passes in - never in any
            // static field on AssemblyScanning itself (see the board card's CoreCLR discussion).
            var assembly = EmitAssembly(("TypeA", new[] { "MethodOne" }));
            var callCount = 0;

            AssemblyScanning.ScanAssemblyMethods(assembly, new HashSet<Assembly>(), _ => callCount++);
            AssemblyScanning.ScanAssemblyMethods(assembly, new HashSet<Assembly>(), _ => callCount++);

            Assert.AreEqual(2, callCount);
        }

        [Test]
        public void ScanAssemblyMethods_SkipsTypes_ExcludedByTheIncludeTypeFilter()
        {
            var assembly = EmitAssembly(("TypeA", new[] { "MethodOne" }), ("TypeB", new[] { "MethodTwo" }));
            var seen = new List<string>();

            AssemblyScanning.ScanAssemblyMethods(assembly, new HashSet<Assembly>(), m => seen.Add(m.Name),
                t => t.Name != "TypeB");

            Assert.AreEqual(new[] { "MethodOne" }, seen);
        }

        [Test]
        public void ScanAssemblyMethods_WithNoIncludeTypeFilter_VisitsEveryType()
        {
            var assembly = EmitAssembly(("TypeA", new[] { "MethodOne" }), ("TypeB", new[] { "MethodTwo" }));
            var seen = new List<string>();

            AssemblyScanning.ScanAssemblyMethods(assembly, new HashSet<Assembly>(), m => seen.Add(m.Name));

            CollectionAssert.AreEquivalent(new[] { "MethodOne", "MethodTwo" }, seen);
        }

        [Test]
        public void ScanAssemblyMethods_SecondCall_IgnoresADifferentIncludeTypeFilter_BecauseTheAssemblyIsAlreadyDeduped()
        {
            // Pins existing, intentional dedup behavior: the HashSet guard is keyed on the assembly alone, so a
            // second call's filter (or lack of one) never gets a chance to run once the first call has scanned it.
            var assembly = EmitAssembly(("TypeA", new[] { "MethodOne" }), ("TypeB", new[] { "MethodTwo" }));
            var scanned = new HashSet<Assembly>();
            var seen = new List<string>();

            AssemblyScanning.ScanAssemblyMethods(assembly, scanned, m => seen.Add(m.Name), t => t.Name != "TypeB");
            AssemblyScanning.ScanAssemblyMethods(assembly, scanned, m => seen.Add(m.Name));

            Assert.AreEqual(new[] { "MethodOne" }, seen);
        }

        static Assembly EmitAssembly(params (string typeName, string[] methodNames)[] types)
        {
            var name = new AssemblyName("PickleDynamicScan_" + Guid.NewGuid().ToString("N"));
            var assembly = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
            var module = assembly.DefineDynamicModule(name.Name);
            foreach (var (typeName, methodNames) in types)
            {
                var type = module.DefineType(typeName, TypeAttributes.Public | TypeAttributes.Class);
                type.DefineDefaultConstructor(MethodAttributes.Public);
                foreach (var methodName in methodNames)
                {
                    var builder = type.DefineMethod(methodName, MethodAttributes.Public, typeof(void), Type.EmptyTypes);
                    builder.GetILGenerator().Emit(OpCodes.Ret);
                }
                type.CreateType();
            }
            return assembly;
        }
    }
}
