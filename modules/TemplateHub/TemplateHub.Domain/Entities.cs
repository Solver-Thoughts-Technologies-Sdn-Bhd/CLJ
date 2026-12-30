namespace TemplateHub.Domain;

public class FlowNode
{
    public string Id { get; set; } = "";
    public string Shape { get; set; } = "process";
    public string Label { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; } = 160;
    public int H { get; set; } = 64;
    public FlowNode Clone() => (FlowNode)MemberwiseClone();
}

public class FlowEdge
{
    public string Id { get; set; } = "";
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Label { get; set; } = "";
    public bool Dashed { get; set; }
    public FlowEdge Clone() => (FlowEdge)MemberwiseClone();
}

public class FlowchartData
{
    public string Direction { get; set; } = "TB";
    public bool Snap { get; set; } = true;
    public bool Grid { get; set; } = true;
    public int NodeGap { get; set; } = 70;
    public int RankGap { get; set; } = 96;
    public string Connector { get; set; } = "orthogonal";
    public string Arrow { get; set; } = "arrow";
    public int Stroke { get; set; } = 2;
    public string Fill { get; set; } = "#e9f0ff";
    public string Ink { get; set; } = "#12224a";
    public List<FlowNode> Nodes { get; set; } = [];
    public List<FlowEdge> Edges { get; set; } = [];

    public FlowchartData Clone()
    {
        var c = (FlowchartData)MemberwiseClone();
        c.Nodes = Nodes.Select(n => n.Clone()).ToList();
        c.Edges = Edges.Select(e => e.Clone()).ToList();
        return c;
    }
}

public class TemplateBlock
{
    public string Id { get; set; } = "";
    public BlockKind Kind { get; set; }
    public string Text { get; set; } = "";
    public string Text2 { get; set; } = "";
    public string Attribution { get; set; } = "";
    public string Label { get; set; } = "";
    public string Name { get; set; } = "";
    public FieldType FieldType { get; set; } = FieldType.Text;
    public string Placeholder { get; set; } = "";
    public string Options { get; set; } = "";
    public string Caption { get; set; } = "";
    public bool Required { get; set; }
    public bool Half { get; set; }
    public bool DropCap { get; set; }
    public int Height { get; set; }
    public FlowchartData? Flow { get; set; }
    public string Layout { get; set; } = "vertical";
    public string DefaultValue { get; set; } = "";
}

public class TemplateDesign
{
    public string PageSize { get; set; } = "a4";
    public int Margin { get; set; } = 56;
    public int Columns { get; set; } = 1;
    public int Zoom { get; set; } = 90;
    public bool Guides { get; set; }
    public string Font { get; set; } = "serif";
    public int BaseSize { get; set; } = 15;
    public double LineHeight { get; set; } = 1.6;
    public string Accent { get; set; } = "#2f6bff";
    public bool Header { get; set; } = true;
    public bool Footer { get; set; } = true;
    public string HeaderStyle { get; set; } = "accent";
}

public class Template
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public TemplateType Type { get; set; } = TemplateType.Article;
    public TemplateStatus Status { get; set; } = TemplateStatus.Draft;
    public List<TemplateBlock> Blocks { get; set; } = [];
    public TemplateDesign Design { get; set; } = new();
    public bool IsDeleted { get; set; }
    public string CreatedBy { get; set; } = "System";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class SavedView
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Tab { get; set; } = "all";
    public string TypeFilter { get; set; } = "all";
    public string SortBy { get; set; } = "updated";
    public string CreatedBy { get; set; } = "System";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ScenarioRef
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public Guid? TemplateId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class TemplateAuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime WhenUtc { get; set; } = DateTime.UtcNow;
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
    public string Details { get; set; } = "";
}
