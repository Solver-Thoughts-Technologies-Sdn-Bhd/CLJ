using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Courts;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf
{
    public sealed class LegalPdfConversionService : ILegalPdfConversionService
    {
        private readonly PdfConversionService _coreConverter;

        public LegalPdfConversionService(PdfConversionService coreConverter)
        {
            _coreConverter = coreConverter;
        }

        public LegalConversionWithStateDto Convert(
            byte[] pdfBytes,
            string documentId,
            string language = LegalDocumentLanguages.Auto,
            CancellationToken ct = default)
        {
            var sw = Stopwatch.StartNew();
            var result = _coreConverter.Convert(pdfBytes, documentId, language, ct);
            sw.Stop();

            return new LegalConversionWithStateDto
            {
                Response = MapToDto(result, isConfirmed: false, sw.Elapsed.TotalMilliseconds),
                SerializedState = JsonSerializer.Serialize(result)
            };
        }

        public LegalConversionWithStateDto ConfirmClassification(
            string serializedState,
            string courtId,
            string trialType,
            string publicationType)
        {
            var sw = Stopwatch.StartNew();
            var result = JsonSerializer.Deserialize<ConversionResult>(serializedState)
                ?? throw new ConversionException("Review state could not be deserialized.");

            var updated = _coreConverter.ConfirmClassification(result, courtId, trialType, publicationType);
            sw.Stop();

            return new LegalConversionWithStateDto
            {
                Response = MapToDto(updated, isConfirmed: true, sw.Elapsed.TotalMilliseconds),
                SerializedState = JsonSerializer.Serialize(updated)
            };
        }

        public IReadOnlyList<CourtOptionDto> GetSupportedCourts()
        {
            return CourtCatalog.All
                .Select(c => new CourtOptionDto
                {
                    Id = c.Id,
                    Name = c.Name,
                    Aliases = c.Family
                })
                .ToList();
        }

        private static LegalConversionResponseDto MapToDto(ConversionResult res, bool isConfirmed, double elapsedMs)
        {
            var meta = res.Metadata;
            return new LegalConversionResponseDto
            {
                Success = true,
                Message = isConfirmed ? "Classification confirmed and XML regenerated." : "PDF converted successfully.",
                Xml = res.Xml,
                TablesXml = res.TablesXml,
                PageTablesXml = res.PageTablesXml,
                PageCount = res.PageCount,
                NeedsReview = res.NeedsReview,
                IsConfirmed = isConfirmed,
                ElapsedMilliseconds = elapsedMs,
                Metadata = new LegalMetadataDto
                {
                    DocumentId = meta.DocumentId,
                    CaseNumber = meta.CaseNumber,
                    CaseNumberDisplay = meta.CaseNumberDisplay,
                    CaseNumberLabel = meta.CaseNumberLabel,
                    Title = meta.Title,
                    Court = meta.Court,
                    Country = meta.Country,
                    Judge = meta.Judge,
                    JudgmentDate = meta.JudgmentDate,
                    Counsel = meta.Counsel,
                    Language = meta.Language,
                    HeaderLanguage = meta.HeaderLanguage,
                    CounselLanguage = meta.CounselLanguage,
                    LanguageOverridden = meta.LanguageOverridden,
                    ActNumber = meta.ActNumber,
                    ExtractedTableCount = meta.ExtractedTables?.Count ?? 0,
                    Classification = meta.Classification == null ? null : new LegalClassificationDto
                    {
                        CourtId = meta.Classification.CourtId,
                        TrialType = meta.Classification.TrialType,
                        PublicationType = meta.Classification.PublicationType,
                        Evidence = meta.Classification.Evidence,
                        DetectedCourtId = meta.Classification.DetectedCourtId,
                        Source = meta.Classification.Source,
                        NeedsReview = meta.Classification.NeedsReview
                    },
                    Detection = meta.Detection == null ? null : new LegalLanguageDetectionDto
                    {
                        PrimaryLanguage = meta.Detection.PrimaryLanguage,
                        CoverLanguage = meta.Detection.CoverLanguage,
                        Confidence = meta.Detection.Confidence,
                        IsMixed = meta.Detection.IsMixed,
                        IsFallback = meta.Detection.IsFallback,
                        CoverMethod = meta.Detection.CoverMethod,
                        CoverFallback = meta.Detection.CoverIsFallback
                    },
                    Parties = meta.Parties.Select(p => new LegalPartyDto
                    {
                        Name = p.Name,
                        Role = p.Role,
                        CompanyNumber = p.CompanyNumber,
                        RegistrationLabel = p.RegistrationLabel,
                        Details = p.Details
                    }).ToList(),
                    Structures = meta.Structures.Select(s => new LegalStructureDto
                    {
                        Type = s.Type,
                        Number = s.Number,
                        Name = s.Title,
                        Page = s.Page
                    }).ToList(),
                    Warnings = meta.Warnings.ToList()
                }
            };
        }
    }
}
