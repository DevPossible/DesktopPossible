using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames
{
    /// <summary>An isolated edit of the display settings owned by a monitoring frame.</summary>
    public sealed class MonitoringFrameDraft
    {
        public string Id { get; }
        public string Title { get; set; }
        public MonitoringLayout Layout { get; set; }
        public List<MonitorPlacement> Placements { get; }

        public MonitoringFrameDraft(JObject frame)
        {
            Id = (string?)frame["Id"] ?? "";
            Title = (string?)frame["Title"] ?? "Hardware Monitoring";
            Layout = Enum.TryParse((string?)frame["MonitoringLayout"], out MonitoringLayout layout) ? layout : MonitoringLayout.Cards;
            Placements = frame["MonitorPlacements"]?.ToObject<List<MonitorPlacement>>() ?? new();
        }

        public bool Move(int index, int offset)
        {
            int target = index + offset;
            if (index < 0 || index >= Placements.Count || target < 0 || target >= Placements.Count) return false;
            var item = Placements[index]; Placements.RemoveAt(index); Placements.Insert(target, item);
            return true;
        }

        public void ApplyTo(JObject frame)
        {
            if (string.IsNullOrWhiteSpace(Id) || (string?)frame["Id"] != Id || (string?)frame["ItemsType"] != MonitoringFrameManager.Type)
                throw new InvalidOperationException("This monitoring frame no longer exists in the current profile.");
            if (string.IsNullOrWhiteSpace(Title) || !Enum.IsDefined(Layout))
                throw new ArgumentException("Enter a frame name and choose a layout.");
            foreach (var placement in Placements)
            {
                if (placement == null || string.IsNullOrWhiteSpace(placement.Id) || string.IsNullOrWhiteSpace(placement.MonitorId) || !Enum.IsDefined(placement.Visualization))
                    throw new ArgumentException("Choose a shared monitor and visualization for every display.");
                if (!double.IsFinite(placement.Minimum) || !double.IsFinite(placement.Maximum) || placement.Maximum <= placement.Minimum || !double.IsFinite(placement.Maximum - placement.Minimum))
                    throw new ArgumentException("Each display needs a finite scale with its maximum greater than its minimum.");
            }
            if (Placements.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != Placements.Count)
                throw new ArgumentException("Display IDs must be unique.");
            var placements = JArray.FromObject(Placements);
            frame["Title"] = Title.Trim();
            frame["MonitoringLayout"] = Layout.ToString();
            frame["MonitorPlacements"] = placements;
        }
    }
}
