import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { normalizePurchaseBillStatus } from '../api/purchaseBillsApi';
import {
  computeTotalAllocated,
  computeUnappliedAmount,
  isBillPayableStatus,
  normalizeSupplierPaymentStatus,
  SupplierPaymentDto,
  SupplierPaymentSummaryDto
} from '../api/supplierPaymentsApi';
import { AuthContext, AuthContextValue } from '../auth/AuthContext';
import { SupplierPaymentDetailPage } from '../features/purchasing/pages/SupplierPaymentDetailPage';
import { SupplierPaymentsPage } from '../features/purchasing/pages/SupplierPaymentsPage';

const mockGetSupplierPayments = vi.fn();
const mockGetSupplierPaymentById = vi.fn();
const mockGetSuppliers = vi.fn();
const mockGetPurchaseBills = vi.fn();
const mockGetAccounts = vi.fn();

vi.mock('../api/supplierPaymentsApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../api/supplierPaymentsApi')>();
  return {
    ...actual,
    getSupplierPayments: (...args: unknown[]) => mockGetSupplierPayments(...args),
    getSupplierPaymentById: (...args: unknown[]) => mockGetSupplierPaymentById(...args)
  };
});

vi.mock('../api/purchasingApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../api/purchasingApi')>();
  return {
    ...actual,
    getSuppliers: (...args: unknown[]) => mockGetSuppliers(...args)
  };
});

vi.mock('../api/purchaseBillsApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../api/purchaseBillsApi')>();
  return {
    ...actual,
    getPurchaseBills: (...args: unknown[]) => mockGetPurchaseBills(...args)
  };
});

vi.mock('../api/accountingApi', async (importOriginal) => {
  const actual = await importOriginal<typeof import('../api/accountingApi')>();
  return {
    ...actual,
    getAccounts: (...args: unknown[]) => mockGetAccounts(...args)
  };
});

function makeAuthValue(permissions: string[]): AuthContextValue {
  return {
    user: {
      id: 'u1',
      email: 'ap@example.com',
      displayName: 'AP Clerk',
      isActive: true,
      roles: ['Accountant'],
      permissions
    },
    isAuthenticated: true,
    isInitializing: false,
    login: async () => {
      throw new Error('not used');
    },
    logout: async () => {},
    refreshUser: async () => {}
  };
}

function renderWithProviders(
  ui: React.ReactElement,
  permissions: string[],
  initialEntry = '/purchasing/payments'
) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: { retry: false }
    }
  });
  return render(
    <QueryClientProvider client={queryClient}>
      <AuthContext.Provider value={makeAuthValue(permissions)}>
        <MemoryRouter initialEntries={[initialEntry]}>
          <Routes>
            <Route path="/purchasing/payments" element={ui} />
            <Route path="/purchasing/payments/:id" element={ui} />
          </Routes>
        </MemoryRouter>
      </AuthContext.Provider>
    </QueryClientProvider>
  );
}

const samplePaymentSummary: SupplierPaymentSummaryDto = {
  id: 'pay-1',
  paymentNumber: 'SP-0001',
  supplierId: 'sup-1',
  supplierNameSnapshot: 'Acme Supply Co',
  paymentDate: '2026-12-01',
  currencyCode: 'USD',
  paymentMethod: 'BankTransfer',
  referenceNumber: 'CHK-100',
  amount: 500,
  allocatedAmount: 300,
  unallocatedAmount: 200,
  cashOrBankAccountCode: '1010',
  payableAccountCode: '2000',
  status: 2,
  postedJournalId: 'je-1',
  postedJournalNumber: 'JE-2026-001',
  allocationCount: 1,
  createdAtUtc: '2026-12-01T10:00:00Z',
  postedAtUtc: '2026-12-01T11:00:00Z'
};

const samplePaymentDetailDraft: SupplierPaymentDto = {
  id: 'pay-draft',
  paymentNumber: 'SP-0002',
  supplierId: 'sup-1',
  supplierNameSnapshot: 'Acme Supply Co',
  paymentDate: '2026-12-02',
  currencyCode: 'USD',
  paymentMethod: 'Check',
  referenceNumber: 'CHK-101',
  notes: 'Partial payment',
  amount: 400,
  allocatedAmount: 150,
  unallocatedAmount: 250,
  cashOrBankAccountCode: '1010',
  payableAccountCode: '2000',
  status: 1,
  postedJournalId: null,
  postedJournalNumber: null,
  createdAtUtc: '2026-12-02T09:00:00Z',
  allocations: [
    {
      id: 'alloc-1',
      purchaseBillId: 'bill-1',
      billNumberSnapshot: 'PB-0001',
      allocatedAmount: 150
    }
  ]
};

describe('Supplier Payments helpers & pages', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockGetSuppliers.mockResolvedValue({
      items: [
        {
          id: 'sup-1',
          code: 'SUP-01',
          name: 'Acme Supply Co',
          currencyCode: 'USD',
          isActive: true
        }
      ],
      totalCount: 1,
      page: 1,
      pageSize: 200
    });
    mockGetPurchaseBills.mockResolvedValue({
      items: [
        {
          id: 'bill-1',
          billNumber: 'PB-0001',
          supplierInvoiceNumber: 'INV-900',
          supplierId: 'sup-1',
          supplierName: 'Acme Supply Co',
          billDate: '2026-11-15',
          dueDate: '2026-12-15',
          currencyCode: 'USD',
          status: 'Posted',
          grandTotal: 350,
          outstandingAmount: 250
        }
      ],
      totalCount: 1,
      page: 1,
      pageSize: 200
    });
    mockGetAccounts.mockResolvedValue({
      items: [
        {
          id: 'acc-1',
          code: '1010',
          name: 'Operating Bank',
          type: 'Asset',
          isActive: true,
          isPostable: true
        }
      ],
      totalCount: 1,
      page: 1,
      pageSize: 200
    });
    mockGetSupplierPayments.mockResolvedValue({
      items: [samplePaymentSummary],
      totalCount: 1,
      page: 1,
      pageSize: 20
    });
  });

  it('computes allocation totals, unapplied credit, and normalizes statuses', () => {
    expect(computeTotalAllocated([{ allocatedAmount: 120.25 }, { allocatedAmount: 79.75 }])).toBe(
      200
    );
    expect(computeUnappliedAmount(500, [{ allocatedAmount: 120.25 }, { allocatedAmount: 79.75 }])).toBe(
      300
    );
    expect(computeUnappliedAmount(100, [{ allocatedAmount: 150 }])).toBe(-50);

    expect(normalizeSupplierPaymentStatus(1)).toBe('Draft');
    expect(normalizeSupplierPaymentStatus(2)).toBe('Posted');
    expect(normalizeSupplierPaymentStatus(3)).toBe('Reversed');
    expect(normalizeSupplierPaymentStatus(4)).toBe('Cancelled');
    expect(normalizeSupplierPaymentStatus('posted')).toBe('Posted');

    expect(isBillPayableStatus('Posted')).toBe(true);
    expect(isBillPayableStatus('PartiallyPaid')).toBe(true);
    expect(isBillPayableStatus('Overdue')).toBe(true);
    expect(isBillPayableStatus('Draft')).toBe(false);

    expect(normalizePurchaseBillStatus(6)).toBe('overdue');
    expect(normalizePurchaseBillStatus(7)).toBe('cancelled');
    expect(isBillPayableStatus(6)).toBe(true);
    expect(isBillPayableStatus(7)).toBe(false);
  });

  it('renders SupplierPaymentsPage list and hides create button without manage permission', async () => {
    renderWithProviders(<SupplierPaymentsPage />, ['purchasing.payments.read']);

    await waitFor(() => {
      expect(screen.getByText('SP-0001')).toBeInTheDocument();
    });
    expect(screen.getByRole('cell', { name: 'Acme Supply Co' })).toBeInTheDocument();
    expect(screen.getByText('JE-2026-001')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /New Supplier Payment/i })).not.toBeInTheDocument();
  });

  it('opens create form with manage permission, loads supplier bills, and updates live allocation summary', async () => {
    renderWithProviders(<SupplierPaymentsPage />, [
      'purchasing.payments.read',
      'purchasing.payments.manage'
    ]);

    const newBtn = await screen.findByRole('button', { name: /New Supplier Payment/i });
    fireEvent.click(newBtn);

    const supplierSelect = await screen.findByLabelText(/Supplier \*/i);
    fireEvent.change(supplierSelect, { target: { value: 'sup-1' } });

    await waitFor(() => {
      expect(screen.getByText('PB-0001')).toBeInTheDocument();
    });

    const amountInput = screen.getByLabelText(/Payment Amount \*/i);
    fireEvent.change(amountInput, { target: { value: '300' } });

    const allocInput = screen.getByLabelText('Allocate for PB-0001');
    fireEvent.change(allocInput, { target: { value: '200' } });

    expect(screen.getByText(/Total Allocated:/i).parentElement).toHaveTextContent('200');
    expect(screen.getByText(/Unapplied Credit:/i).parentElement).toHaveTextContent('100');
  });

  it('renders SupplierPaymentDetailPage with permission-gated actions and bill/journal links', async () => {
    mockGetSupplierPaymentById.mockResolvedValue(samplePaymentDetailDraft);

    renderWithProviders(
      <SupplierPaymentDetailPage />,
      ['purchasing.payments.read', 'purchasing.payments.manage', 'purchasing.payments.post'],
      '/purchasing/payments/pay-draft'
    );

    await waitFor(() => {
      expect(screen.getByText('Supplier Payment SP-0002')).toBeInTheDocument();
    });

    const billLinks = screen.getAllByRole('link', { name: 'PB-0001' });
    expect(billLinks[0]).toHaveAttribute('href', '/purchasing/bills/bill-1');

    expect(screen.getByRole('button', { name: /Post Payment/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Cancel Payment/i })).toBeInTheDocument();
    expect(screen.getByText(/Allocate Unapplied Credit/i)).toBeInTheDocument();
  });

  it('hides Post, Cancel, and Allocate actions on detail page with read-only permission', async () => {
    mockGetSupplierPaymentById.mockResolvedValue(samplePaymentDetailDraft);

    renderWithProviders(
      <SupplierPaymentDetailPage />,
      ['purchasing.payments.read'],
      '/purchasing/payments/pay-draft'
    );

    await waitFor(() => {
      expect(screen.getByText('Supplier Payment SP-0002')).toBeInTheDocument();
    });

    expect(screen.queryByRole('button', { name: /Post Payment/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Cancel Payment/i })).not.toBeInTheDocument();
    expect(screen.queryByText(/Allocate Unapplied Credit/i)).not.toBeInTheDocument();
  });
});
