# ADR-0011: Document Numbering, Fiscal Calendar & Multi-Component Tax

- **Status**: Accepted
- **Date**: 2026-12-06

## Context
Before Phase 1 implementation, three domain conventions required explicit resolution:
1. Whether document numbering must guarantee gapless sequences or unique concurrency-safe sequences.
2. Whether fiscal years use arbitrary custom date ranges or standardized monthly periods.
3. Whether document lines support a single tax rate or multiple tax components.

## Decision
1. **Unique, Concurrency-Safe Document Numbering (Not Gapless)**:
   - `NumberSequence` allocates unique, monotonically increasing document numbers using atomic PostgreSQL updates.
   - Gapless numbering is **not** promised in v1 (rolled-back transactions or cancelled drafts may leave gaps) unless a future jurisdiction-specific requirement explicitly mandates gapless sequences.
2. **12 Monthly Fiscal Periods + Optional Adjustment Period**:
   - Each `FiscalYear` is divided into 12 calendar-month `FiscalPeriod`s (`PeriodNumber` 1–12), with an optional Period 13 (`IsAdjustmentPeriod = true`) for year-end closing/adjustment entries.
3. **Multiple Tax Components per Document Line**:
   - Order, receipt, bill, and invoice lines support a collection of tax component lines (e.g., federal + state, or CGST + SGST) rather than a single flat tax rate field, allowing accurate per-component GL posting and tax reporting.

## Consequences
- **Positive**: High concurrency on document creation without serializing entire transactions behind gapless sequence locks; clean monthly financial reporting; supports multi-component tax regimes out of the box.
- **Negative**: Jurisdictions legally requiring strictly gapless invoice numbers will require a dedicated gapless sequence strategy in a future release.
