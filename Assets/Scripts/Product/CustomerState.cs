using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>次の計画で対応可能な問い合わせ、または今週個別回答を完了した問い合わせ。</summary>
public sealed class Inquiry
{
    public string Id { get; }
    public string Topic { get; }
    public string Source { get; }
    public Guid TaskId { get; }
    public int Age { get; }
    public bool Resolved { get; }

    internal Inquiry(string id, string topic, string source, Guid taskId, int age = 0, bool resolved = false)
    {
        Id = id;
        Topic = topic;
        Source = source;
        TaskId = taskId;
        Age = age;
        Resolved = resolved;
    }

    internal Inquiry EndWeek(bool answered)
        => new Inquiry(Id, Topic, Source, TaskId, checked(Age + 1), answered);
}

/// <summary>週末の顧客状況。翌週の計算に使っても過去の週報は変化しない。</summary>
public sealed class CustomerState
{
    public static CustomerState Empty { get; } =
        new CustomerState(0, 70m, "初回公開後に顧客の利用が始まります。", Array.Empty<Inquiry>());

    public int Count { get; }
    public decimal Satisfaction { get; }
    public string Summary { get; }
    public IReadOnlyList<Inquiry> Inquiries { get; }

    internal CustomerState(int count, decimal satisfaction, string summary, IEnumerable<Inquiry> inquiries)
    {
        Count = count;
        Satisfaction = satisfaction;
        Summary = summary;
        Inquiries = inquiries.ToList().AsReadOnly();
    }
}
