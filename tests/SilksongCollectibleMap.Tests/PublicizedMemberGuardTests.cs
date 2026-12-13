using System.Collections.Generic;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class PublicizedMemberGuardTests
    {
        [Fact]
        public void CompiledPluginNeverBindsDirectlyToShadowedUnityFieldsOnAssemblyCSharpTypes()
        {
            string assemblyPath = typeof(TerrainIndex).Assembly.Location;
            Assert.True(File.Exists(assemblyPath), $"Plugin assembly not found at: {assemblyPath}");

            var forbiddenFieldBindings = new List<string>();

            using (var stream = File.OpenRead(assemblyPath))
            using (var peReader = new PEReader(stream))
            {
                MetadataReader reader = peReader.GetMetadataReader();
                foreach (MemberReferenceHandle handle in reader.MemberReferences)
                {
                    MemberReference memberRef = reader.GetMemberReference(handle);
                    if (memberRef.GetKind() != MemberReferenceKind.Field)
                    {
                        continue;
                    }

                    if (memberRef.Parent.Kind != HandleKind.TypeReference)
                    {
                        continue;
                    }

                    TypeReference parentType = reader.GetTypeReference((TypeReferenceHandle)memberRef.Parent);
                    if (parentType.ResolutionScope.Kind != HandleKind.AssemblyReference)
                    {
                        continue;
                    }

                    AssemblyReference scopeAsm = reader.GetAssemblyReference((AssemblyReferenceHandle)parentType.ResolutionScope);
                    string asmName = reader.GetString(scopeAsm.Name);
                    if (asmName != "Assembly-CSharp")
                    {
                        continue;
                    }

                    string fieldName = reader.GetString(memberRef.Name);
                    if (fieldName == "transform" || fieldName == "gameObject")
                    {
                        string typeName = reader.GetString(parentType.Name);
                        forbiddenFieldBindings.Add($"{typeName}::{fieldName}");
                    }
                }
            }

            Assert.True(
                forbiddenFieldBindings.Count == 0,
                "Plugin IL bound directly to publicized private Assembly-CSharp field(s): " +
                string.Join(", ", forbiddenFieldBindings) +
                ". Cast to UnityEngine.Component first (e.g. ((Component)hc).transform) to avoid runtime FieldAccessException.");
        }
    }
}
