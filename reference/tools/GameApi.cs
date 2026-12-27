using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;

public static class MelvorGameMetadata
{
    public static void Write(string gameAssembly, string output)
    {
        string folder = Path.GetDirectoryName(gameAssembly);
        var metadata = new AssemblyLoadContext("MelvorBuildMetadata", isCollectible: true);
        metadata.Resolving += (context, name) =>
        {
            string path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
        };
        try
        {
            var assembly = metadata.LoadFromAssemblyPath(gameAssembly);
            var surfaces = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
            const BindingFlags declared = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            foreach (var type in assembly.GetTypes().Where(type => type.FullName.StartsWith("GamesByMalcs.Melvor2", StringComparison.Ordinal)
                && !type.FullName.Contains('<')))
            {
                var members = new List<string>
                {
                    "type " + type.Attributes + " : " + type.BaseType,
                };
                members.AddRange(type.GetInterfaces().Select(contract => "implements " + contract));
                members.AddRange(type.GetMembers(declared).Where(member => member is not Type && !member.Name.Contains('<')).Select(member =>
                {
                    return member switch
                    {
                        MethodBase method => "method " + method.Attributes + " " + method,
                        FieldInfo field => "field " + field.Attributes + " " + field,
                        PropertyInfo property => "property " + property + " { " + string.Join(", ",
                            property.GetAccessors(nonPublic: true).Select(accessor => accessor.Attributes + " " + accessor.Name)) + " }",
                        EventInfo signal => "event " + signal.EventHandlerType + " " + signal.Name,
                        _ => member.MemberType + " " + member
                    };
                }));
                surfaces.Add(type.FullName, members.Distinct(StringComparer.Ordinal).OrderBy(member => member, StringComparer.Ordinal).ToArray());
            }
            using var stream = File.Create(output);
            JsonSerializer.Serialize(stream, surfaces);
        }
        finally
        {
            metadata.Unload();
        }
    }
}
