export interface EditableDocumentLine {
  key: string;
  productId: string;
  quantity: string;
  unitPrice: string;
  taxRatePercent: string;
  notes: string;
}

export interface DocumentTotalsSummary {
  subtotal: number;
  taxTotal: number;
  grandTotal: number;
}

export function computeDocumentLineTotals(quantity: number, unitPrice: number, taxRatePercent: number): {
  lineSubtotal: number;
  taxAmount: number;
  lineTotal: number;
} {
  const safeQty = Number.isFinite(quantity) && quantity > 0 ? quantity : 0;
  const safePrice = Number.isFinite(unitPrice) && unitPrice >= 0 ? unitPrice : 0;
  const safeTax = Number.isFinite(taxRatePercent) && taxRatePercent >= 0 ? taxRatePercent : 0;
  const lineSubtotal = Math.round(safeQty * safePrice * 10000) / 10000;
  const taxAmount = Math.round(lineSubtotal * (safeTax / 100) * 10000) / 10000;
  const lineTotal = Math.round((lineSubtotal + taxAmount) * 10000) / 10000;
  return { lineSubtotal, taxAmount, lineTotal };
}

export function computeDocumentTotals(lines: ReadonlyArray<{ quantity: number; unitPrice: number; taxRatePercent: number }>): DocumentTotalsSummary {
  let subtotal = 0;
  let taxTotal = 0;
  for (const line of lines) {
    const calc = computeDocumentLineTotals(line.quantity, line.unitPrice, line.taxRatePercent);
    subtotal += calc.lineSubtotal;
    taxTotal += calc.taxAmount;
  }
  subtotal = Math.round(subtotal * 10000) / 10000;
  taxTotal = Math.round(taxTotal * 10000) / 10000;
  return {
    subtotal,
    taxTotal,
    grandTotal: Math.round((subtotal + taxTotal) * 10000) / 10000
  };
}
