using TemplateHub.Application;
using TemplateHub.Domain;

namespace TemplateHub.Infrastructure;

public class TemplateSeedFactory : ITemplateStarterFactory
{
    public List<TemplateBlock> StarterBlocks(TemplateType type) => TemplateSeedData.StarterBlocks(type);
    public TemplateDesign StarterDesign(TemplateType type) => TemplateSeedData.Design(type);
}

public static class TemplateSeedData
{
    private static readonly Guid T1 = Guid.Parse("11111111-1111-4111-8111-000000000001");
    private static readonly Guid T2 = Guid.Parse("11111111-1111-4111-8111-000000000002");
    private static readonly Guid T3 = Guid.Parse("11111111-1111-4111-8111-000000000003");
    private static readonly Guid T4 = Guid.Parse("11111111-1111-4111-8111-000000000004");
    private static readonly Guid T5 = Guid.Parse("11111111-1111-4111-8111-000000000005");
    private static readonly Guid T6 = Guid.Parse("11111111-1111-4111-8111-000000000006");
    private static readonly Guid T7 = Guid.Parse("11111111-1111-4111-8111-000000000007");
    private static readonly Guid T8 = Guid.Parse("11111111-1111-4111-8111-000000000008");
    private static readonly Guid T9 = Guid.Parse("11111111-1111-4111-8111-000000000009");
    private static readonly Guid T10 = Guid.Parse("11111111-1111-4111-8111-000000000010");
    private static readonly Guid T11 = Guid.Parse("11111111-1111-4111-8111-000000000011");
    private static readonly Guid T12 = Guid.Parse("11111111-1111-4111-8111-000000000012");

    private sealed class Bl(string prefix)
    {
        private int _n;
        public readonly List<TemplateBlock> L = [];
        private TemplateBlock Add(BlockKind k) { var b = new TemplateBlock { Id = $"{prefix}-b{++_n}", Kind = k }; L.Add(b); return b; }
        public Bl Title(string t) { Add(BlockKind.Title).Text = t; return this; }
        public Bl Subtitle(string t) { Add(BlockKind.Subtitle).Text = t; return this; }
        public Bl Heading(string t) { Add(BlockKind.Heading).Text = t; return this; }
        public Bl Text(string t, bool drop = false) { var b = Add(BlockKind.Text); b.Text = t; b.DropCap = drop; return this; }
        public Bl Columns(string l, string r) { var b = Add(BlockKind.Columns); b.Text = l; b.Text2 = r; return this; }
        public Bl Image(string label, string caption, int h) { var b = Add(BlockKind.Image); b.Label = label; b.Caption = caption; b.Height = h; return this; }
        public Bl Quote(string t, string who) { var b = Add(BlockKind.Quote); b.Text = t; b.Attribution = who; return this; }
        public Bl Divider() { Add(BlockKind.Divider); return this; }
        public Bl Spacer(int h) { Add(BlockKind.Spacer).Height = h; return this; }
        public Bl Flow(FlowchartData f) { Add(BlockKind.Flowchart).Flow = f; return this; }
        public Bl Radio(string label, string name, string options, string layout, string def, bool req, bool half)
        {
            var b = Add(BlockKind.Field);
            b.Label = label; b.Name = name; b.FieldType = FieldType.Radio; b.Options = options;
            b.Layout = layout; b.DefaultValue = def; b.Required = req; b.Half = half;
            return this;
        }
        public Bl Field(string label, string name, FieldType ft = FieldType.Text, string ph = "", bool req = false, bool half = false, string opts = "")
        {
            var b = Add(BlockKind.Field);
            b.Label = label; b.Name = name; b.FieldType = ft; b.Placeholder = ph; b.Required = req; b.Half = half; b.Options = opts;
            return this;
        }
    }

    private static List<TemplateBlock> Article(string p, string title, string sub, string pull, string who) => new Bl(p)
        .Title(title).Subtitle(sub)
        .Image("Hero image", "Photograph: a craftsperson at work in the shophouse district", 220)
        .Text("For three generations the lane behind Armenian Street has smelled of hot wax and sawdust. Mornings begin early here, with shutters rolling up one after another and the first radios tuned to the same station.", true)
        .Text("What has changed is who is walking in. A younger crowd now queues for hand-stitched shoes, rattan furniture and bespoke signboards.")
        .Heading("A trade, not a souvenir")
        .Text("Craftspeople talk about repair, about tools that last, and about apprentices who stay long enough to be trusted with the customers' own measurements.")
        .Quote(pull, who)
        .L;

    private static List<TemplateBlock> Bulletin(string p, string title, string sub) => new Bl(p)
        .Title(title).Subtitle(sub).Divider()
        .Heading("This month at a glance")
        .Columns("Events\n\nSat 4 Jan · Gotong-royong clean-up, 8:00 am\nWed 15 Jan · Association meeting, 8:30 pm",
                 "Contributors\n\nHajah Rokiah — recipes corner\nMr Chong — repair café volunteers\nPuan Sarimah — reading hour")
        .Text("Bins will be collected on Tuesdays and Fridays. Please register bulky waste with the management office.")
        .Heading("Subscribe to the bulletin")
        .Field("Your name", "subscriber_name", FieldType.Text, "Full name", true, true)
        .Field("Email address", "subscriber_email", FieldType.Email, "you@example.com", true, true)
        .L;

    private static List<TemplateBlock> Journal(string p, string title, string authors) => new Bl(p)
        .Title(title).Subtitle(authors)
        .Heading("Abstract")
        .Text("This study examines surface temperature differentials between built-up districts and adjacent vegetated areas over a twelve-year period.")
        .Heading("1. Introduction")
        .Text("Rapid urban expansion alters the surface energy balance through reduced evapotranspiration, increased thermal mass and anthropogenic heat release.")
        .Image("Fig. 1", "Fig. 1. Mean nocturnal temperature differential by land-cover class, 2012–2024.", 150)
        .Heading("2. Methods")
        .Text("Land surface temperature was retrieved at 30 m resolution and aggregated to monthly means.")
        .L;

    private static List<TemplateBlock> Legal(string p, string title, string intro, string partyHeading, string clause, string consent,
        bool contactRadio = false, bool businessRadio = false)
    {
        var bl = new Bl(p).Title(title).Text(intro).Divider().Heading(partyHeading)
            .Field("Full legal name", "full_legal_name", FieldType.Text, "As shown on your identity card", true)
            .Field("Residential address", "residential_address", FieldType.Textarea, "Unit, street, taman", true)
            .Field("City", "city", FieldType.Text, "", true, true)
            .Field("State", "state", FieldType.Text, "", true, true)
            .Field("Phone", "phone", FieldType.Tel, "+60 12-345 6789", false, true);
        if (contactRadio) bl.Radio("Preferred contact method", "preferred_contact", "Email, Phone", "vertical", "", true, true);
        bl.Field("Email", "email", FieldType.Email, "name@example.com", true);
        if (businessRadio) bl.Radio("Business type", "business_type", "Sole Proprietor, Partnership, Sdn Bhd", "horizontal", "", true, false);
        bl.Field("Start date", "start_date", FieldType.Date, "", true)
            .Heading("Terms")
            .Text(clause)
            .Field(consent, "consent", FieldType.Checkbox, "", true)
            .Spacer(16)
            .Field("Signature", "signature", FieldType.Signature, "Type your full name to sign", true, true)
            .Field("Date", "signed_date", FieldType.Date, "", true, true);
        return bl.L;
    }

    private static FlowNode N(string id, string shape, string label, int x, int y, int w, int h) =>
        new() { Id = id, Shape = shape, Label = label, X = x, Y = y, W = w, H = h };
    private static FlowEdge E(string id, string from, string to, string label = "", bool dashed = false) =>
        new() { Id = id, From = from, To = to, Label = label, Dashed = dashed };

    private static FlowchartData ApprovalFlow(string p) => new()
    {
        Direction = "TB", Snap = true, Grid = true, NodeGap = 70, RankGap = 96, Connector = "orthogonal", Arrow = "arrow",
        Stroke = 2, Fill = "#e3f5fa", Ink = "#12224a",
        Nodes =
        [
            N(p + "-n1", "terminator", "Start", 165, 20, 150, 54),
            N(p + "-n2", "process", "Submit Draft", 160, 114, 160, 62),
            N(p + "-n3", "decision", "Approved?", 165, 216, 150, 90),
            N(p + "-n4", "process", "Publish", 160, 346, 160, 62),
            N(p + "-n5", "process", "Revise Draft", 380, 230, 150, 62),
            N(p + "-n6", "terminator", "Done", 165, 448, 150, 54)
        ],
        Edges =
        [
            E(p + "-e1", p + "-n1", p + "-n2"),
            E(p + "-e2", p + "-n2", p + "-n3"),
            E(p + "-e3", p + "-n3", p + "-n4", "Yes"),
            E(p + "-e4", p + "-n3", p + "-n5", "No"),
            E(p + "-e5", p + "-n5", p + "-n2", "Resubmit", true),
            E(p + "-e6", p + "-n4", p + "-n6")
        ]
    };

    private static FlowchartData OnboardingFlow(string p) => new()
    {
        Direction = "LR", Snap = true, Grid = true, NodeGap = 60, RankGap = 80, Connector = "orthogonal", Arrow = "arrow",
        Stroke = 2, Fill = "#e9f0ff", Ink = "#12224a",
        Nodes =
        [
            N(p + "-n1", "terminator", "Offer Accepted", 20, 120, 150, 54),
            N(p + "-n2", "process", "HR Checklist", 210, 116, 150, 62),
            N(p + "-n3", "decision", "IT Ready?", 400, 102, 140, 90),
            N(p + "-n4", "process", "Welcome Pack", 580, 116, 150, 62)
        ],
        Edges =
        [
            E(p + "-e1", p + "-n1", p + "-n2"),
            E(p + "-e2", p + "-n2", p + "-n3"),
            E(p + "-e3", p + "-n3", p + "-n4", "Yes")
        ]
    };

    private static List<TemplateBlock> FlowDoc(string p, string title, string sub, FlowchartData flow) =>
        new Bl(p).Title(title).Subtitle(sub).Flow(flow).L;

    public static TemplateDesign Design(TemplateType t) => t switch
    {
        TemplateType.Article => new TemplateDesign { PageSize = "a4", Margin = 56, Columns = 2, Zoom = 90, Font = "serif", BaseSize = 15, LineHeight = 1.6, Accent = "#c2373f", HeaderStyle = "accent" },
        TemplateType.Bulletin => new TemplateDesign { PageSize = "a4", Margin = 48, Columns = 1, Zoom = 90, Font = "sans", BaseSize = 14, LineHeight = 1.55, Accent = "#2f6bff", HeaderStyle = "accent" },
        TemplateType.Journal => new TemplateDesign { PageSize = "letter", Margin = 60, Columns = 2, Zoom = 90, Font = "serif", BaseSize = 13, LineHeight = 1.5, Accent = "#12224a", HeaderStyle = "plain" },
        TemplateType.Flowchart => new TemplateDesign { PageSize = "a4", Margin = 48, Columns = 1, Zoom = 90, Font = "sans", BaseSize = 14, LineHeight = 1.55, Accent = "#0e93b4", HeaderStyle = "plain" },
        _ => new TemplateDesign { PageSize = "a4", Margin = 64, Columns = 1, Zoom = 90, Font = "sans", BaseSize = 14, LineHeight = 1.55, Accent = "#12224a", HeaderStyle = "plain" }
    };

    public static List<TemplateBlock> StarterBlocks(TemplateType type) => type switch
    {
        TemplateType.Article => Article("s", "Your headline goes here", "A short standfirst that sets up the story", "A line from the piece that deserves a second look.", "Source name"),
        TemplateType.Bulletin => Bulletin("s", "Community Bulletin", "News, notices and events"),
        TemplateType.Journal => Journal("s", "Title of the Study", "Author One and Author Two"),
        TemplateType.Flowchart => FlowDoc("s", "Process Flow", "Describe what this process achieves and who owns it.", ApprovalFlow("s")),
        _ => Legal("s", "Agreement Title", "Describe the purpose of this form and who it applies to.", "Party details",
            "State the key terms here. Keep each clause short and specific.", "I have read and accept these terms", true)
    };

    private static Template Make(Guid id, string name, TemplateType type, TemplateStatus status, TimeSpan age, List<TemplateBlock> blocks, Action<TemplateDesign>? tweak = null)
    {
        var d = Design(type);
        tweak?.Invoke(d);
        var dt = DateTime.UtcNow - age;
        return new Template { Id = id, Name = name, Type = type, Status = status, CreatedAt = dt, UpdatedAt = dt, Blocks = blocks, Design = d, CreatedBy = "System" };
    }

    public static IReadOnlyList<Template> Templates() =>
    [
        Make(T1, "Feature Article", TemplateType.Article, TemplateStatus.Active, TimeSpan.FromHours(2),
            Article("t1", "The Quiet Revival of Penang's Heritage Trades", "Why a new generation is queuing for hand-made goods in the oldest lanes of George Town",
                "We are not selling the past. We are selling something that is still made properly.", "Master cobbler, Lebuh Armenian")),
        Make(T2, "Community Bulletin", TemplateType.Bulletin, TemplateStatus.Active, TimeSpan.FromHours(5),
            Bulletin("t2", "Taman Desa Community Bulletin", "News, notices and neighbourhood events · January edition")),
        Make(T3, "Academic Journal", TemplateType.Journal, TemplateStatus.Active, TimeSpan.FromDays(1),
            Journal("t3", "Urban Heat Island Effects in the Klang Valley: A Longitudinal Assessment", "N. A. Rahman, W. M. Tan and K. Suppiah")),
        Make(T4, "Employment Agreement", TemplateType.LegalForm, TemplateStatus.Active, TimeSpan.FromHours(26),
            Legal("t4", "Employment Agreement", "This agreement is made between the Company and the Employee named below.", "Employee details",
                "The Employee agrees to perform the duties assigned in good faith and give one month's written notice before resignation.", "I have read and accept the terms of this agreement")),
        Make(T5, "Non-Disclosure Agreement", TemplateType.LegalForm, TemplateStatus.Active, TimeSpan.FromDays(3),
            Legal("t5", "Non-Disclosure Agreement", "This agreement protects confidential information shared between the parties.", "Receiving party",
                "Each party shall hold the other's Confidential Information in strict confidence for three years.", "I agree to keep all disclosed information confidential")),
        Make(T6, "Monthly Newsletter", TemplateType.Bulletin, TemplateStatus.Draft, TimeSpan.FromMinutes(40),
            Bulletin("t6", "The Monthly Digest", "What the team shipped, learned and planned this month"), d => d.Accent = "#0e93b4"),
        Make(T7, "Research Brief", TemplateType.Article, TemplateStatus.Draft, TimeSpan.FromDays(2),
            Article("t7", "Cash, Cards and QR: How Households Pay in 2026", "A short brief on payment habits across urban and rural Malaysia",
                "Convenience wins every time, until the network is down.", "Survey respondent, Kota Bharu"), d => d.Accent = "#7a5af8"),
        Make(T8, "Vendor Registration", TemplateType.LegalForm, TemplateStatus.Inactive, TimeSpan.FromDays(9),
            Legal("t8", "Vendor Registration", "Complete this form to be listed as an approved vendor.", "Vendor details",
                "The Vendor confirms that the information supplied is accurate and holds all licences required to trade.", "I confirm the information above is accurate", false, true)),
        Make(T9, "Annual Report", TemplateType.Journal, TemplateStatus.Archived, TimeSpan.FromDays(30),
            Journal("t9", "Annual Report 2025: Programmes, Partners and Outcomes", "Prepared by the Research and Communications Office"), d => d.Accent = "#178a5b"),
        Make(T10, "Event Announcement", TemplateType.Bulletin, TemplateStatus.Active, TimeSpan.FromHours(6),
            Bulletin("t10", "Merdeka Community Fun Run", "Register now for the 5 km and 10 km routes around Tasik Perdana"), d => d.Accent = "#df9a26"),
        Make(T11, "Document Approval Flow", TemplateType.Flowchart, TemplateStatus.Active, TimeSpan.FromHours(3),
            FlowDoc("t11", "Document Approval Flow", "Submit, review and publish. Rejected documents return to the author.", ApprovalFlow("t11"))),
        Make(T12, "Employee Onboarding Pipeline", TemplateType.Flowchart, TemplateStatus.Draft, TimeSpan.FromMinutes(20),
            FlowDoc("t12", "Employee Onboarding Pipeline", "From HR checklist to welcome pack, with an IT readiness check.", OnboardingFlow("t12")), d => d.PageSize = "web")
    ];

    public static IReadOnlyList<SavedView> SavedViews() =>
    [
        new SavedView { Id = Guid.Parse("22222222-2222-4222-8222-000000000001"), Name = "Active legal forms", Tab = "active", TypeFilter = "legal", SortBy = "updated", CreatedBy = "System" }
    ];

    public static IReadOnlyList<ScenarioRef> Scenarios() =>
    [
        new ScenarioRef { Id = Guid.Parse("33333333-3333-4333-8333-000000000001"), Name = "Weekly Bulletin", TemplateId = T2 },
        new ScenarioRef { Id = Guid.Parse("33333333-3333-4333-8333-000000000002"), Name = "Research Articles", TemplateId = T1 },
        new ScenarioRef { Id = Guid.Parse("33333333-3333-4333-8333-000000000003"), Name = "Quarterly Journal", TemplateId = T3 },
        new ScenarioRef { Id = Guid.Parse("33333333-3333-4333-8333-000000000004"), Name = "Employee Onboarding", TemplateId = T4 },
        new ScenarioRef { Id = Guid.Parse("33333333-3333-4333-8333-000000000005"), Name = "Vendor Registration", TemplateId = T8 },
        new ScenarioRef { Id = Guid.Parse("33333333-3333-4333-8333-000000000006"), Name = "Approval Workflow", TemplateId = T11 }
    ];
}
