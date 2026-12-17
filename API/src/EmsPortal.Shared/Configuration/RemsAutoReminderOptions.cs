namespace EmsPortal.Shared.Configuration;

/// <summary>The automatic COP form reminders, bound from <c>Rems:AutoReminders</c>.</summary>
public sealed class RemsAutoReminderOptions
{
    /// <summary>Off stops only these; the manual Send reminder is unaffected.</summary>
    public bool Enabled { get; set; } = true;
}
