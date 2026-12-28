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
    private List<ChecklistItem> tasks;
    private List<ChecklistItem> undoTasks;

    public IReadOnlyList<ChecklistItem> Tasks => tasks;
    public bool CanUndo => undoTasks != null;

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
        ReplaceTasks(new List<ChecklistItem>(tasks) { task });
        undoTasks?.Add(task);
    }

    public void Update(ChecklistItem task, string title, bool completed)
    {
        if (string.IsNullOrWhiteSpace(title))
            return;

        var index = tasks.IndexOf(task);
        if (index < 0)
            return;

        var replacement = new ChecklistItem { Title = title.Trim(), Completed = completed };
        var next = new List<ChecklistItem>(tasks) { [index] = replacement };
        Save(next);
        task.Title = replacement.Title;
        task.Completed = completed;
    }

    public void Remove(Predicate<ChecklistItem> match)
    {
        var previous = tasks;
        var remaining = tasks.FindAll(task => !match(task));
        if (remaining.Count == tasks.Count)
            return;

        ReplaceTasks(remaining);
        undoTasks = previous;
    }

    public void UndoRemoval()
    {
        if (!CanUndo)
            return;

        ReplaceTasks(undoTasks);
        undoTasks = null;
    }

    private void ReplaceTasks(List<ChecklistItem> next)
    {
        Save(next);
        tasks = next;
    }

    private void Save(List<ChecklistItem> items)
    {
        var temporary = path + ".tmp";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            serializer.WriteObject(file, items);
            file.Flush(true);
        }

        if (File.Exists(path))
            File.Replace(temporary, path, path + ".bak");
        else
            File.Move(temporary, path);
    }
}
