using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;
namespace XMLAutoTagger.Infrastructure.Services.LegalPdf.Parsing;

/// <summary>Independent case-family rules, usable with PDF bytes or previously extracted text.
/// ParseDocument reuses the converter's cached pages; it never reopens the PDF.</summary>
public interface ICaseParser {
 string FileType {get;}
 CaseRuleMetadata ParsePdf(byte[] pdf,string documentId,string language=DocumentLanguages.Auto,CancellationToken cancellationToken=default);
 CaseRuleMetadata ParseText(string text,string documentId,string language=DocumentLanguages.Auto,CancellationToken cancellationToken=default);
 CaseRuleMetadata ParseDocument(CaseTextDocument document,CancellationToken cancellationToken=default);
}
public record CaseTextDocument(string DocumentId,IReadOnlyList<string> Pages,string Language=DocumentLanguages.Auto) {
 public string Text=>string.Join("\n",Pages);
 public string Header=>string.Join("\n",Pages.Take(3));
 // Small files still need a bounded closing region, not the cover's Before/Chairman entry.
 public string Bottom=>Pages.Count>=3?string.Join("\n",Pages.TakeLast(2)):string.Join("\n",Text.Split('\n').TakeLast(Math.Max(12,(int)Math.Ceiling(Text.Split('\n').Length*.45))));
 public bool IsMalay=>Language==DocumentLanguages.BahasaMalaysia||Language=="ms"||
  Language==DocumentLanguages.Auto&&ParserText.Match(Header,@"\b(?:DALAM MAHKAMAH|MAHKAMAH PERUSAHAAN|ANTARA|TAHUN)\b").Success;
}
/// <summary>Warnings are diagnostic data, not extra publication XML elements.
/// CaseNumber is the source identifier; CaseNumberDisplay is the publication CASENUMBER value.</summary>
public sealed record CaseRuleMetadata {
 public string FileType {get;init;}="";
 public string DocumentId {get;init;}="";
 public bool IsPlaceholder {get;init;}
 public string CaseNumber {get;init;}="";
 public string CaseNumberDisplay {get;init;}="";
 public string Title {get;init;}="";
 public string Court {get;init;}="";
 public string Judge {get;init;}="";
 public string JudgementDate {get;init;}="";
 public List<string> Warnings {get;init;}=[];
 public XElement ToXml()=>new(DocumentId,new XElement("TITLE",Title),new XElement("COURT",Court),new XElement("JUDGE",Judge),new XElement("CASENUMBER",CaseNumberDisplay),new XElement("JUDGEMENTDATE",JudgementDate));
 public void ApplyTo(CaseMetadata metadata,bool includeCourt=true) {
  if(IsPlaceholder)return;
  metadata.CaseNumber=CaseNumber;metadata.CaseNumberDisplay=CaseNumberDisplay;metadata.Title=Title;
  if(includeCourt)metadata.Court=Court;
  metadata.Judge=Judge;
  // CLJU date extraction is a compatibility fallback; its new rules do not redefine dates.
  if(FileType=="ILRU"||JudgementDate.Length>0)metadata.JudgmentDate=JudgementDate;
  foreach(var warning in Warnings)if(!metadata.Warnings.Contains(warning))metadata.Warnings.Add(warning);
 }
}
