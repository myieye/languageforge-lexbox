using SyncChecks.RawFwData;

namespace SyncChecks.Simulator;

/// <summary>Reads the known entries from the raw files of a project.</summary>
public static class KnownEntryFiles
{
    extension(RawProject project)
    {
        public bool HasEntry(int entry) => project.Objects.ContainsKey(SimulatedProject.EntryId(entry).ToString());

        public string? Text(Guid id, string property, string? writingSystem = null) =>
            project.Objects[id.ToString()].Parts.GetValueOrDefault(new(property, writingSystem))?.Value;

        public string? Gloss(int entry, int sense, string writingSystem = "en") =>
            project.Text(SimulatedProject.SenseId(entry, sense), "Gloss", writingSystem);

        /// <summary>The English glosses of an entry's senses in order.</summary>
        public string?[] Glosses(int entry) =>
            [.. project.OwnedBy(entry, "Senses").Select(sense => project.Text(Guid.Parse(sense), "Gloss", "en"))];

        /// <summary>The runs of a definition, with * around italic and _ around bold ones.</summary>
        public string Definition(int entry, int sense) =>
            string.Concat(project.Objects[SimulatedProject.SenseId(entry, sense).ToString()].Parts[new("Definition", "en")].Elements("Run")
                .Select(run => run.Attribute("italic") is not null ? $"*{run.Value}*" : run.Attribute("bold") is not null ? $"_{run.Value}_" : run.Value));

        public string[] OwnedBy(int entry, string property) =>
            project.Objects[SimulatedProject.EntryId(entry).ToString()].OwnedObjects.GetValueOrDefault(property, []);
    }
}
