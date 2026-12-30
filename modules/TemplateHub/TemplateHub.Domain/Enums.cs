using System.Text.Json.Serialization;

namespace TemplateHub.Domain;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TemplateType { Article, Bulletin, Journal, LegalForm, Flowchart }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TemplateStatus { Active, Draft, Inactive, Archived }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BlockKind { Title, Subtitle, Heading, Text, Columns, Image, Quote, Divider, Spacer, Field, Flowchart }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FieldType { Text, Textarea, Email, Tel, Date, Select, Checkbox, Signature, Radio }
