using System.Reflection;

namespace QuestingBots.Server;

internal static class BuildPropertyTests
{
    internal static void Verify()
    {
        var assembly = typeof(ModMetadata).Assembly;
        var metadata = new ModMetadata();

        DatabaseModificationTests.Check(assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title == metadata.Name,
            "The server assembly title differs from its mod metadata");
        DatabaseModificationTests.Check(assembly.GetName().Version == new Version($"{metadata.Version}.0"),
            "The server assembly version differs from its mod metadata");
        DatabaseModificationTests.Check(metadata.SptVersion.IsSatisfied(new SemanticVersioning.Version("5.0.0")) &&
            !metadata.SptVersion.IsSatisfied(new SemanticVersioning.Version("4.1.0")),
            "The server metadata does not target SPT 5.0.0");
    }
}
