using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HamerSoft.Pickle.Editor.Discovery;
using HamerSoft.Pickle.Editor.Execution;
using NUnit.Framework;

namespace HamerSoft.Pickle.Tests.Editor.Execution
{
    public class PickleFeatureRunTests
    {
        [Test]
        public void Registry_ExcludesStepsFromAPickleIgnoredType_EvenThoughTheyCarryRealStepAttributes()
        {
            var assembly = EmitAssemblyWithOneIgnoredAndOneLiveStepClass();
            var run = new PickleFeatureRun("F", assembly);

            Assert.IsFalse(run.Registry.Bindings.Any(b => b.DeclaringType.Name == "IgnoredSteps"));
            Assert.IsTrue(run.Registry.Bindings.Any(b => b.DeclaringType.Name == "LiveSteps"));
        }

        static Assembly EmitAssemblyWithOneIgnoredAndOneLiveStepClass()
        {
            var name = new AssemblyName("PickleDynamicIgnore_" + Guid.NewGuid().ToString("N"));
            var assembly = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
            var module = assembly.DefineDynamicModule(name.Name);

            DefineStepClass(module, "IgnoredSteps", "^an ignored step$", typeof(PickleIgnoreAttribute));
            DefineStepClass(module, "LiveSteps", "^a live step$", null);

            return assembly;
        }

        static void DefineStepClass(ModuleBuilder module, string typeName, string pattern, Type classAttribute)
        {
            var type = module.DefineType(typeName, TypeAttributes.Public | TypeAttributes.Class);
            type.DefineDefaultConstructor(MethodAttributes.Public);
            if (classAttribute != null)
                type.SetCustomAttribute(new CustomAttributeBuilder(classAttribute.GetConstructor(Type.EmptyTypes), Array.Empty<object>()));

            var method = type.DefineMethod("Step", MethodAttributes.Public, typeof(void), Type.EmptyTypes);
            method.GetILGenerator().Emit(OpCodes.Ret);
            var given = typeof(GivenAttribute).GetConstructor(new[] { typeof(string) });
            method.SetCustomAttribute(new CustomAttributeBuilder(given, new object[] { pattern }));

            type.CreateType();
        }
    }
}
