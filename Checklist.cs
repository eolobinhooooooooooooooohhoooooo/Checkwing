using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;

namespace Checkwing;

public sealed class ChecklistItem
{
    public string Title { get; set; }
    public bool Completed { get; set; }
}

internal sealed class Checklist
{
    private readonly string path;
    private readonly DataContractJsonSerializer serializer = new(typeof(List<ChecklistItem>));
    private readonly List<ChecklistItem> tasks;
    private List<(ChecklistItem Task, int Position)> removed = new();

    public IReadOnlyList<ChecklistItem> Tasks => tasks;
    public bool CanUndo => removed.Count > 0;

    public Checklist(string path)
    {
        this.path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        try
        {
            using var file = File.OpenRead(path);
            tasks = (List<ChecklistItem>)serializer.ReadObject(file);
            if (tasks == null || tasks.Any(task => string.IsNullOrWhiteSpace(task?.Title)))
                throw new InvalidDataException("Invalid task data.");
        }
        catch (FileNotFoundException)
        {
            tasks = new();
        }
    }

    public void Add(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return;

        var task = new ChecklistItem { Title = title.Trim() };
        Save(tasks.Append(task));
        tasks.Add(task);
    }

    public void Update(ChecklistItem task, string title, bool completed)
    {
        if (string.IsNullOrWhiteSpace(title))
            return;

        var replacement = new ChecklistItem { Title = title.Trim(), Completed = completed };
        Save(tasks.Select(item => item == task ? replacement : item));
        task.Title = replacement.Title;
        task.Completed = completed;
    }

    public void Remove(Predicate<ChecklistItem> match)
    {
        var deleted = tasks.Select((task, index) => (Task: task, Position: index))
            .Where(entry => match(entry.Task)).ToList();
        if (deleted.Count == 0)
            return;

        Save(tasks.Where(task => !match(task)));
        tasks.RemoveAll(match);
        removed = deleted;
    }

    public void UndoRemoval()
    {
        if (!CanUndo)
            return;

        var restored = tasks.ToList();
        foreach (var entry in removed)
            restored.Insert(entry.Position, entry.Task);

        Save(restored);
        tasks.Clear();
        tasks.AddRange(restored);
        removed.Clear();
    }

    private void Save(IEnumerable<ChecklistItem> items)
    {
        var temporary = path + ".tmp";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            serializer.WriteObject(file, items.ToList());
            file.Flush(true);
        }

        if (File.Exists(path))
            File.Replace(temporary, path, path + ".bak");
        else
            File.Move(temporary, path);
    }
}
