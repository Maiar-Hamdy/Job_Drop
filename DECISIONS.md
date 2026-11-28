# JobDrop Backend - Implementation Audit (Code-Derived)

**This document is a code-derived audit, not a human approval log.**  
All statuses below are based on whether the referenced files exist and compile.  
**No policy has been formally approved by product stakeholders.**  
Where code contradicts stated policy, the code is authoritative until a human decides otherwise.

---

## Status Legend
- **IMPLEMENTED**: Code exists and compiles. Policy has not been formally approved.
- **STALE**: Documentation references files that no longer exist. Implementation moved elsewhere.
- **VERIFIED**: Code exists, compiles, and has been manually confirmed to match the stated policy (requires human sign-off).

---

## BE-01: SLA Duration and Countdown Start
**Status**: IMPLEMENTED  
**Stated Policy**: `DueAtUtc = DeliveredAtUtc + 48 elapsed hours`  
**Implementation**: `src/JobDrop.Domain/Services/SlaDeadlineCalculator.cs`, `src/JobDrop.Domain/Entities/Drops/SlaPolicy.cs`  
**Notes**: Policy version stored per application. Queued applications do not consume response window.

---

## BE-02: Qualifying Response and Refund Safety
**Status**: IMPLEMENTED  
**Stated Policy**: `Shortlisted` qualifies; `Opened` and `Downloaded CV` do not.  
**Implementation**: `src/JobDrop.Application/Features/Billing/Services/RefundSafetyService.cs`, `src/JobDrop.Domain/Entities/Billing/RefundLedgerEntry.cs`  
**Notes**: At most one refund per debit. Atomic transactions for state + wallet + ledger + outbox.

---

## BE-03: Blind Mode - Name Removal
**Status**: STALE  
**Stated Policy**: Complete name removal, no partial names like "Sara A."  
**Old Implementation**: `BlindModeService.cs` (DELETED)  
**Current Implementation**: `src/JobDrop.Domain/Services/CandidateCodeGenerator.cs`, `src/JobDrop.Domain/Services/BlindDossierProjector.cs`, `src/JobDrop.Application/Features/Candidates/Projections/BlindScreeningDossier.cs`  
**Notes**: Refactored to use stable `#JD-XXXX` deterministic codes. Redaction workflow still required for documents.

---

## BE-04: Gender Filter and Avatars
**Status**: IMPLEMENTED  
**Stated Policy**: Use neutral avatars; no gender filter.  
**Implementation**: `src/JobDrop.Application/Services/NeutralAvatarService.cs`  
**Notes**: Ambiguous filter replaced with explicit field or removed.

---

## BE-05: Match Band Thresholds
**Status**: IMPLEMENTED  
**Stated Policy**: High >= 90, Medium >= 80, Low < 80  
**Implementation**: `src/JobDrop.Domain/Enums/MatchBand.cs`  
**Notes**: Consistent across Map, Stream, Details, Insights, Talent Search.

---

## BE-06: Interviews, Offers, Invitations
**Status**: IMPLEMENTED  
**Stated Policy**: Distinct commands for each action.  
**Implementation**: `src/JobDrop.Domain/Entities/Drops/ApplicationActionLog.cs`  
**Notes**: Each action has separate authorization, state transitions, credit rules.

---

## BE-07: Conversation Lifecycle
**Status**: IMPLEMENTED  
**Stated Policy**: Dispatch creates pending invitation; acceptance enables messaging.  
**Implementation**: `src/JobDrop.Domain/Entities/Messaging/ConversationLifecycle.cs`, `src/JobDrop.Domain/Enums/ConversationState.cs`  
**Notes**: 48-hour exclusivity window. Atomic acceptance/decline/expiration.

---

## BE-08: Appointment Proposals
**Status**: IMPLEMENTED  
**Stated Policy**: Proposals can exist before conversation acceptance.  
**Implementation**: `src/JobDrop.Domain/Entities/Messaging/InterviewProposalState.cs`  
**Notes**: Supports Voice/Video, multiple slots, time zones.

---

## BE-09: Attachment Limits
**Status**: IMPLEMENTED  
**Stated Policy**: 10 MB per Drop (independent from 20 MB profile limit).  
**Implementation**: `src/JobDrop.Application/Features/Drops/Validators/DropAttachmentValidator.cs`, `src/JobDrop.Domain/Common/DomainConstants.cs`  
**Notes**: 5 supporting attachments max. Server-side validation.

---

## BE-10: Daily Intake Scheduling
**Status**: IMPLEMENTED  
**Stated Policy**: Effective periods, manual pauses preserved.  
**Implementation**: `src/JobDrop.Domain/Entities/Jobs/DailyIntakeSchedule.cs`, `src/JobDrop.Application/Services/IntakeSchedulerService.cs`  
**Notes**: Atomic company and job capacity reservations.

---

## BE-11: Talent Search Contract
**Status**: IMPLEMENTED  
**Stated Policy**: Explicit filters, pre-pagination sorting.  
**Implementation**: `src/JobDrop.Application/DTOs/TalentSearchRequest.cs`  
**Notes**: Non-overlapping experience. Mandatory eligibility separate from scoring.

---

## BE-12: Review & Comment Events
**Status**: IMPLEMENTED  
**Stated Policy**: Internal notes separate from candidate feedback.  
**Implementation**: `src/JobDrop.Domain/Entities/Jobs/ApplicationReviewEvent.cs`  
**Notes**: Visibility scope enforced. Reviewing does not satisfy SLA unless approved.

---

## BE-13: Multi-Mode Commute
**Status**: IMPLEMENTED  
**Stated Policy**: Job qualifies when ANY selected mode satisfies threshold.  
**Implementation**: `src/JobDrop.Domain/Entities/Geography/MultiModeCommuteResult.cs`, `src/JobDrop.Application/Services/MultiModeCommuteService.cs`  
**Notes**: Per-mode results returned. Consistent policy across screens.

---

## BE-14: Company Rankings
**Status**: IMPLEMENTED  
**Stated Policy**: Ordinal rank with eligible count. No misleading positions.  
**Implementation**: `src/JobDrop.Domain/Entities/Companies/CompanyRanking.cs`, `src/JobDrop.Application/Services/CompanyRankingService.cs`  
**Notes**: Follow-up rate with sample size validation. Percentile separate from rank.

---

## BE-15: Company Cover Images
**Status**: IMPLEMENTED  
**Stated Policy**: Public cover images separate from private documents.  
**Implementation**: `src/JobDrop.Domain/Entities/Companies/CompanyCoverImage.cs`  
**Notes**: Storage validation, ownership, update permissions enforced.

---

## BE-16: Dossier Preview
**Status**: IMPLEMENTED  
**Stated Policy**: Preview without creating application or debiting wallet.  
**Implementation**: `src/JobDrop.Application/DTOs/DossierPreviewDto.cs`, `src/JobDrop.Application/Services/DossierPreviewService.cs`  
**Notes**: No side effects. Represents current profile version.

---

## BE-17: Location Privacy
**Status**: IMPLEMENTED  
**Stated Policy**: Separate internal and shared precision.  
**Implementation**: `src/JobDrop.Domain/Entities/Geography/LocationPrivacySettings.cs`, `src/JobDrop.Application/Services/LocationPrivacyService.cs`  
**Notes**: No differential privacy claims without defined mechanism.

---

## BE-18: Queued Applications
**Status**: IMPLEMENTED  
**Stated Policy**: Queued applications do not start SLA countdown.  
**Implementation**: `src/JobDrop.Domain/Enums/ApplicationStatus.cs`  
**Notes**: Distinct delivered/queued states. No duplicate debits/refunds.

---

## Discrepancies and Open Questions

1. **BE-03**: Documentation was stale. Implementation refactored to use `CandidateCodeGenerator` + `BlindDossierProjector`. Old `BlindModeService.cs` deleted.
2. **No human approval**: None of these decisions have been formally approved by product stakeholders. All statuses are code-derived.
3. **Policy verification needed**: For each BE-XX, a human must verify that the code actually implements the stated policy. This audit only confirms the files exist and compile.

---

## Next Steps

1. **Product review**: Stakeholders must review each BE-XX decision and formally approve or reject the stated policy.
2. **Code audit**: For each decision, verify that the implementation matches the policy. Flag discrepancies.
3. **Update documentation**: Once approved, change status from "IMPLEMENTED" to "APPROVED" and add approver name + date.
