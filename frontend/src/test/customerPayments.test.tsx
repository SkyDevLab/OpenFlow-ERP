import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  computeAllocationSummary,
  computeRemainingAllocatable,
  CustomerPaymentDetailDto,
  CustomerPaymentSummaryDto,
  isInvoicePayable,
  validateCustomerPaymentAllocations
} from '../api/customerPaymentsApi';
import { httpClient } from '../api/httpClient';
import { AuthContext, AuthContextValue } from '../auth/AuthContext';
import { CustomerPaymentDetailPage } from '../features/sales/pages/CustomerPaymentDetailPage';
import { CustomerPaymentsPage } from '../features/sales/pages/CustomerPaymentsPage';

function makeAuthValue(permissions: string[]): AuthContextValue {
  return {
    user: {
      id: 'u1',
      email: 'ar@example.com',
      displayName: 'AR Clerk',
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
  ui: React.ReactNode,
  permissions: string[],
  initialEntries: string[] = ['/sales/payments']
) {
  const queryClient = new QueryClient({
    defaultOptions: {
      queries: {
        retry: false
      }
    }
  });

  return render(
    <QueryClientProvider client={queryClient}>
      <AuthContext.Provider value={makeAuthValue(permissions)}>
        <MemoryRouter initialEntries={initialEntries}>{ui}</MemoryRouter>
      </AuthContext.Provider>
    </QueryClientProvider>
  );
}

describe('Customer payments allocation helpers', () => {
  it('computes allocation summary and unapplied credit accurately', () => {
    const summary = computeAllocationSummary(500, [
      { allocatedAmount: 200.25 },
      { allocatedAmount: 150.5 }
    ]);
    expect(summary.paymentAmount).toBe(500);
    expect(summary.totalAllocated).toBe(350.75);
    expect(summary.unappliedAmount).toBe(149.25);

    expect(computeRemainingAllocatable(149.25, 300)).toBe(149.25);
    expect(computeRemainingAllocatable(149.25, 100)).toBe(100);
    expect(computeRemainingAllocatable(-10, 100)).toBe(0);
  });

  it('filters payable invoices and validates allocation bounds', () => {
    expect(isInvoicePayable({ outstandingAmount: 100, status: 'Posted' })).toBe(true);
    expect(isInvoicePayable({ outstandingAmount: 50, status: 'PartiallyPaid' })).toBe(true);
    expect(isInvoicePayable({ outstandingAmount: 25, status: 'Overdue' })).toBe(true);
    expect(isInvoicePayable({ outstandingAmount: 0, status: 'Posted' })).toBe(false);
    expect(isInvoicePayable({ outstandingAmount: 100, status: 'Draft' })).toBe(false);

    expect(
      validateCustomerPaymentAllocations(200, [
        { salesInvoiceId: 'i1', invoiceNumber: 'INV-1', allocatedAmount: 250, outstandingAmount: 300 }
      ])
    ).toContain('cannot exceed available payment amount');

    expect(
      validateCustomerPaymentAllocations(500, [
        { salesInvoiceId: 'i1', invoiceNumber: 'INV-1', allocatedAmount: 250, outstandingAmount: 200 }
      ])
    ).toContain('exceeds its outstanding balance');

    expect(
      validateCustomerPaymentAllocations(500, [
        { salesInvoiceId: 'i1', invoiceNumber: 'INV-1', allocatedAmount: 200, outstandingAmount: 200 },
        { salesInvoiceId: 'i2', invoiceNumber: 'INV-2', allocatedAmount: 150, outstandingAmount: 300 }
      ])
    ).toBeNull();
  });
});

describe('CustomerPaymentsPage & CustomerPaymentDetailPage', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('hides Record Payment button without sales.payments.manage and renders payment list', async () => {
    const payment: CustomerPaymentSummaryDto = {
      id: 'p1',
      paymentNumber: 'PAY-0001',
      customerId: 'c1',
      customerName: 'Acme Corp',
      paymentDate: '2026-12-01',
      currencyCode: 'USD',
      paymentMethod: 'BankTransfer',
      referenceNumber: 'WIRE-1',
      amount: 1200,
      allocatedAmount: 1000,
      unallocatedAmount: 200,
      status: 'Posted',
      postedJournalId: 'j1',
      postedJournalNumber: 'JE-0010',
      createdAtUtc: '2026-12-01T10:00:00Z'
    };

    vi.spyOn(httpClient, 'request').mockImplementation(async (path: string) => {
      if (path.startsWith('/api/sales/payments?')) {
        return { items: [payment], page: 1, pageSize: 20, totalCount: 1 };
      }
      if (path.startsWith('/api/sales/customers?')) {
        return {
          items: [{ id: 'c1', code: 'C001', name: 'Acme Corp', isActive: true }],
          page: 1,
          pageSize: 200,
          totalCount: 1
        };
      }
      throw new Error(`Unexpected request: ${path}`);
    });

    renderWithProviders(<CustomerPaymentsPage />, ['sales.payments.read']);

    expect(await screen.findByText('PAY-0001')).toBeInTheDocument();
    expect(screen.getByText('JE-0010')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /\+ Record Payment/i })).not.toBeInTheDocument();
  });

  it('allows creating a payment with customer open invoices and Auto-fill Full when sales.payments.manage is granted', async () => {
    vi.spyOn(httpClient, 'request').mockImplementation(async (path: string) => {
      if (path.startsWith('/api/sales/payments?')) {
        return { items: [], page: 1, pageSize: 20, totalCount: 0 };
      }
      if (path.startsWith('/api/sales/customers?')) {
        return {
          items: [{ id: 'c1', code: 'C001', name: 'Acme Corp', isActive: true }],
          page: 1,
          pageSize: 200,
          totalCount: 1
        };
      }
      if (path.startsWith('/api/accounting/accounts?')) {
        return {
          items: [
            {
              id: 'a1',
              code: '1010',
              name: 'Operating Bank',
              type: 'Asset',
              isActive: true,
              isPostable: true
            }
          ],
          page: 1,
          pageSize: 200,
          totalCount: 1
        };
      }
      if (path.startsWith('/api/sales/invoices?')) {
        return {
          items: [
            {
              id: 'inv1',
              invoiceNumber: 'INV-1001',
              salesOrderId: 'so1',
              salesOrderNumber: 'SO-1',
              customerId: 'c1',
              customerName: 'Acme Corp',
              invoiceDate: '2026-11-15',
              dueDate: '2026-12-15',
              currencyCode: 'USD',
              status: 'Posted',
              subtotal: 400,
              taxTotal: 0,
              grandTotal: 400,
              outstandingAmount: 400,
              createdAtUtc: '2026-11-15T10:00:00Z'
            }
          ],
          page: 1,
          pageSize: 200,
          totalCount: 1
        };
      }
      throw new Error(`Unexpected request: ${path}`);
    });

    renderWithProviders(<CustomerPaymentsPage />, ['sales.payments.read', 'sales.payments.manage']);

    const recordBtn = await screen.findByRole('button', { name: /\+ Record Payment/i });
    fireEvent.click(recordBtn);

    const customerSelect = await screen.findByLabelText(/Customer \*/i);
    fireEvent.change(customerSelect, { target: { value: 'c1' } });

    expect(await screen.findByText('INV-1001')).toBeInTheDocument();

    const autoFillBtn = screen.getByRole('button', { name: /Auto-fill Full/i });
    fireEvent.click(autoFillBtn);

    const allocInput = screen.getByLabelText('Allocate amount for INV-1001') as HTMLInputElement;
    expect(allocInput.value).toBe('400');
  });

  it('renders CustomerPaymentDetailPage actions based on status and permissions', async () => {
    const postedDetail: CustomerPaymentDetailDto = {
      id: 'p1',
      paymentNumber: 'PAY-0001',
      customerId: 'c1',
      customerName: 'Acme Corp',
      paymentDate: '2026-12-01',
      currencyCode: 'USD',
      paymentMethod: 'BankTransfer',
      referenceNumber: 'WIRE-1',
      amount: 1000,
      allocatedAmount: 600,
      unallocatedAmount: 400,
      status: 'Posted',
      cashOrBankAccountCode: '1010',
      receivableAccountCode: '1100',
      postedJournalId: 'j1',
      postedJournalNumber: 'JE-0010',
      createdAtUtc: '2026-12-01T10:00:00Z',
      postedAtUtc: '2026-12-01T10:05:00Z',
      allocations: [
        {
          id: 'al1',
          salesInvoiceId: 'inv1',
          invoiceNumber: 'INV-1001',
          allocatedAmount: 600
        }
      ]
    };

    vi.spyOn(httpClient, 'request').mockImplementation(async (path: string) => {
      if (path === '/api/sales/payments/p1') {
        return postedDetail;
      }
      if (path.startsWith('/api/sales/invoices?')) {
        return {
          items: [
            {
              id: 'inv2',
              invoiceNumber: 'INV-1002',
              salesOrderId: 'so2',
              salesOrderNumber: 'SO-2',
              customerId: 'c1',
              customerName: 'Acme Corp',
              invoiceDate: '2026-11-20',
              dueDate: '2026-12-20',
              currencyCode: 'USD',
              status: 'Posted',
              subtotal: 300,
              taxTotal: 0,
              grandTotal: 300,
              outstandingAmount: 300,
              createdAtUtc: '2026-11-20T10:00:00Z'
            }
          ],
          page: 1,
          pageSize: 200,
          totalCount: 1
        };
      }
      throw new Error(`Unexpected request: ${path}`);
    });

    renderWithProviders(
      <Routes>
        <Route path="/sales/payments/:id" element={<CustomerPaymentDetailPage />} />
      </Routes>,
      ['sales.payments.read', 'sales.payments.manage', 'sales.payments.post'],
      ['/sales/payments/p1']
    );

    expect(await screen.findByText('Payment PAY-0001')).toBeInTheDocument();
    expect(screen.getByText('JE-0010')).toBeInTheDocument();
    expect(screen.getByText('INV-1001')).toBeInTheDocument();
    expect(screen.getByText(/Allocate Remaining Unapplied Credit/i)).toBeInTheDocument();
    expect(await screen.findByText('INV-1002')).toBeInTheDocument();

    const reverseBtn = screen.getByRole('button', { name: /Reverse Payment/i });
    fireEvent.click(reverseBtn);
    await waitFor(() => {
      expect(screen.getByLabelText(/Reversal Reason \*/i)).toBeInTheDocument();
    });
  });
});
