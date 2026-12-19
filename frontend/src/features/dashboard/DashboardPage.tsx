import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { getActiveCatalogCategories, getCatalogProducts } from '../../api/catalogProductsApi';
import type { CatalogProductDto, CategoryDto } from '../../api/catalogTypes';
import { getDashboard, getValuedStock } from '../../api/inventoryDashboardApi';
import type { InventoryDashboardDto, ValuedStockItemDto } from '../../api/inventoryTypes';
import { getCompanySettings } from '../../api/organizationApi';
import {
  getPurchaseBills,
  normalizePurchaseBillStatus,
  type PurchaseBillSummaryDto
} from '../../api/purchaseBillsApi';
import {
  getSalesInvoices,
  normalizeSalesInvoiceStatus,
  type SalesInvoiceSummaryDto
} from '../../api/salesInvoicesApi';
import { PermissionGate } from '../../auth/PermissionGate';
import { useAuth } from '../../auth/useAuth';
import { usePermission } from '../../auth/usePermission';
import {
  AccountingIcon,
  CardPayIcon,
  CatalogIcon,
  DocumentIcon,
  InventoryIcon,
  OrganizationIcon,
  PurchasingIcon,
  SalesIcon,
  SecurityIcon
} from '../../components/ErpIcons';

type RangeKey = '30' | '90' | '365';

const POSTED_DOC_STATUSES = new Set(['Posted', 'PartiallyPaid', 'Paid', 'Overdue']);
const DONUT_COLORS = ['#7c3aed', '#38bdf8', '#10b981', '#f59e0b', '#cbd5e1'];

function getGreeting(): string {
  const hour = new Date().getHours();
  if (hour < 12) return 'Good Morning!';
  if (hour < 17) return 'Good Afternoon!';
  return 'Good Evening!';
}

function formatMoney(amount: number, currencyCode: string, compact = false): string {
  try {
    return new Intl.NumberFormat(undefined, {
      style: 'currency',
      currency: currencyCode || 'USD',
      notation: compact && Math.abs(amount) >= 100000 ? 'compact' : 'standard',
      maximumFractionDigits: compact ? 2 : 0
    }).format(amount);
  } catch {
    return `${currencyCode || 'USD'} ${amount.toLocaleString()}`;
  }
}

function buildSparklinePath(values: number[]): string {
  const pts = values.length >= 2 ? values : [0, 0];
  const max = Math.max(...pts, 1);
  const w = 64;
  const h = 24;
  return pts
    .map((v, i) => {
      const x = (i / (pts.length - 1)) * w;
      const y = h - (v / max) * (h - 4) - 2;
      return `${i === 0 ? 'M' : 'L'}${x.toFixed(1)},${y.toFixed(1)}`;
    })
    .join(' ');
}

function buildSmoothLinePath(points: { x: number; y: number }[]): string {
  if (points.length === 0) return '';
  if (points.length === 1) return `M${points[0].x},${points[0].y}`;
  let d = `M${points[0].x.toFixed(1)},${points[0].y.toFixed(1)}`;
  for (let i = 0; i < points.length - 1; i++) {
    const p0 = points[i];
    const p1 = points[i + 1];
    const cx = ((p0.x + p1.x) / 2).toFixed(1);
    d += ` C${cx},${p0.y.toFixed(1)} ${cx},${p1.y.toFixed(1)} ${p1.x.toFixed(1)},${p1.y.toFixed(1)}`;
  }
  return d;
}

export function DashboardPage() {
  const { user } = useAuth();
  const { hasPermission } = usePermission();
  const [rangeDays, setRangeDays] = useState<RangeKey>('30');
  const [currencyCode, setCurrencyCode] = useState('USD');
  const [inventoryDash, setInventoryDash] = useState<InventoryDashboardDto | null>(null);
  const [valuedStock, setValuedStock] = useState<ValuedStockItemDto[]>([]);
  const [products, setProducts] = useState<CatalogProductDto[]>([]);
  const [categories, setCategories] = useState<CategoryDto[]>([]);
  const [invoices, setInvoices] = useState<SalesInvoiceSummaryDto[]>([]);
  const [bills, setBills] = useState<PurchaseBillSummaryDto[]>([]);
  const [loading, setLoading] = useState(true);

  const canReadSales = hasPermission('sales.invoices.read');
  const canReadPurchasing = hasPermission('purchasing.bills.read');
  const canReadInventory = hasPermission('inventory.stock.read');
  const canReadCatalog = hasPermission('catalog.products.read');
  const canReadOrg = hasPermission('organization.company.read');

  useEffect(() => {
    const controller = new AbortController();
    let active = true;

    async function load() {
      setLoading(true);
      const tasks: Promise<void>[] = [];

      if (canReadOrg) {
        tasks.push(
          getCompanySettings(controller.signal)
            .then((s) => {
              if (active && s?.baseCurrencyCode) setCurrencyCode(s.baseCurrencyCode);
            })
            .catch(() => {})
        );
      }

      if (canReadInventory) {
        tasks.push(
          getDashboard(controller.signal)
            .then((d) => {
              if (active) {
                setInventoryDash(d);
                if (d.currencyCode && !canReadOrg) setCurrencyCode(d.currencyCode);
              }
            })
            .catch(() => {}),
          getValuedStock({ page: 1, pageSize: 100 }, controller.signal)
            .then((res) => {
              if (active) setValuedStock(res.items ?? []);
            })
            .catch(() => {})
        );
      }

      if (canReadCatalog) {
        tasks.push(
          getCatalogProducts({ page: 1, pageSize: 100 }, controller.signal)
            .then((res) => {
              if (active) setProducts(res.items ?? []);
            })
            .catch(() => {}),
          getActiveCatalogCategories(controller.signal)
            .then((cats) => {
              if (active) setCategories(cats?.items ?? []);
            })
            .catch(() => {})
        );
      }

      if (canReadSales) {
        tasks.push(
          getSalesInvoices({ page: 1, pageSize: 100 }, controller.signal)
            .then((res) => {
              if (active) setInvoices(res.items ?? []);
            })
            .catch(() => {})
        );
      }

      if (canReadPurchasing) {
        tasks.push(
          getPurchaseBills({ page: 1, pageSize: 100 }, controller.signal)
            .then((res) => {
              if (active) setBills(res.items ?? []);
            })
            .catch(() => {})
        );
      }

      await Promise.all(tasks);
      if (active) setLoading(false);
    }

    void load();
    return () => {
      active = false;
      controller.abort();
    };
  }, [canReadCatalog, canReadInventory, canReadOrg, canReadPurchasing, canReadSales]);

  const metrics = useMemo(() => {
    const days = Number(rangeDays);
    const now = new Date();
    const start = new Date(now);
    start.setHours(0, 0, 0, 0);
    start.setDate(start.getDate() - (days - 1));

    const postedInvoices = invoices.filter((inv) =>
      POSTED_DOC_STATUSES.has(normalizeSalesInvoiceStatus(inv.status))
    );
    const periodInvoices = postedInvoices.filter(
      (inv) => new Date(inv.invoiceDate) >= start
    );
    const totalSales = periodInvoices.reduce((sum, inv) => sum + inv.grandTotal, 0);
    const totalAr = postedInvoices.reduce((sum, inv) => sum + inv.outstandingAmount, 0);

    const postedBills = bills.filter((bill) =>
      POSTED_DOC_STATUSES.has(normalizePurchaseBillStatus(bill.status))
    );
    const periodBills = postedBills.filter(
      (bill) => new Date(bill.billDate) >= start
    );
    const totalPurchases = periodBills.reduce((sum, bill) => sum + bill.grandTotal, 0);
    const totalAp = postedBills.reduce((sum, bill) => sum + bill.outstandingAmount, 0);

    const bucketCount = 10;
    const bucketMs = Math.max(1, Math.floor((now.getTime() - start.getTime()) / bucketCount));
    const buckets = Array.from({ length: bucketCount }, (_, idx) => {
      const bStart = new Date(start.getTime() + idx * bucketMs);
      const bEnd = idx === bucketCount - 1 ? now : new Date(start.getTime() + (idx + 1) * bucketMs);
      const salesSum = periodInvoices
        .filter((i) => {
          const t = new Date(i.invoiceDate).getTime();
          return t >= bStart.getTime() && t <= bEnd.getTime();
        })
        .reduce((s, i) => s + i.grandTotal, 0);
      const purchasesSum = periodBills
        .filter((b) => {
          const t = new Date(b.billDate).getTime();
          return t >= bStart.getTime() && t <= bEnd.getTime();
        })
        .reduce((s, b) => s + b.grandTotal, 0);
      return {
        label: bStart.toLocaleDateString(undefined, { month: 'short', day: 'numeric' }),
        sales: salesSum,
        purchases: purchasesSum
      };
    });

    return {
      totalSales,
      salesCount: periodInvoices.length,
      totalPurchases,
      purchasesCount: periodBills.length,
      totalAr,
      openArCount: postedInvoices.filter((i) => i.outstandingAmount > 0).length,
      totalAp,
      openApCount: postedBills.filter((b) => b.outstandingAmount > 0).length,
      buckets
    };
  }, [bills, invoices, rangeDays]);

  const categorySlices = useMemo(() => {
    const catNameMap = new Map<string, string>();
    for (const c of categories) {
      catNameMap.set(c.id, c.name);
    }

    const productCatMap = new Map<string, string>();
    for (const p of products) {
      productCatMap.set(p.id, catNameMap.get(p.categoryId) ?? 'Uncategorized');
    }

    const totalsByCat = new Map<string, number>();
    for (const item of valuedStock) {
      if (item.totalValue <= 0) continue;
      const cat = productCatMap.get(item.productId) ?? 'Inventory Items';
      totalsByCat.set(cat, (totalsByCat.get(cat) ?? 0) + item.totalValue);
    }

    const sorted = Array.from(totalsByCat.entries()).sort((a, b) => b[1] - a[1]);
    const grand = sorted.reduce((s, [, v]) => s + v, 0);
    if (grand <= 0) return [];

    const top = sorted.slice(0, 4);
    const othersVal = sorted.slice(4).reduce((s, [, v]) => s + v, 0);
    if (othersVal > 0) top.push(['Others', othersVal]);

    return top.map(([name, value], idx) => ({
      name,
      value,
      percent: (value / grand) * 100,
      color: DONUT_COLORS[idx % DONUT_COLORS.length]
    }));
  }, [categories, products, valuedStock]);

  const chartGeometry = useMemo(() => {
    const w = 580;
    const h = 210;
    const padL = 48;
    const padR = 16;
    const padT = 16;
    const padB = 28;
    const innerW = w - padL - padR;
    const innerH = h - padT - padB;
    const maxVal = Math.max(
      ...metrics.buckets.flatMap((b) => [b.sales, b.purchases]),
      10
    );

    const toPts = (key: 'sales' | 'purchases') =>
      metrics.buckets.map((b, i) => ({
        x: padL + (i / Math.max(1, metrics.buckets.length - 1)) * innerW,
        y: padT + innerH - (b[key] / maxVal) * innerH
      }));

    const salesPts = toPts('sales');
    const purchPts = toPts('purchases');
    const salesLine = buildSmoothLinePath(salesPts);
    const purchLine = buildSmoothLinePath(purchPts);
    const baseLineY = padT + innerH;
    const salesArea =
      salesPts.length > 0
        ? `${salesLine} L${salesPts[salesPts.length - 1].x.toFixed(1)},${baseLineY} L${salesPts[0].x.toFixed(1)},${baseLineY} Z`
        : '';
    const purchArea =
      purchPts.length > 0
        ? `${purchLine} L${purchPts[purchPts.length - 1].x.toFixed(1)},${baseLineY} L${purchPts[0].x.toFixed(1)},${baseLineY} Z`
        : '';

    return { w, h, padL, padR, padT, innerW, innerH, maxVal, salesPts, purchPts, salesLine, purchLine, salesArea, purchArea };
  }, [metrics.buckets]);

  const kpiCards = [
    {
      label: 'Total Sales',
      value: canReadSales ? formatMoney(metrics.totalSales, currencyCode) : 'Restricted',
      meta: canReadSales ? `${metrics.salesCount} posted invoice(s)` : 'Permission required',
      metaColor: '#16a34a',
      bg: '#f5f2ff',
      iconBg: '#e9e2ff',
      iconColor: '#6d28d9',
      sparkColor: '#8b5cf6',
      spark: metrics.buckets.map((b) => b.sales),
      icon: <CatalogIcon size={20} />
    },
    {
      label: 'Total Purchases',
      value: canReadPurchasing ? formatMoney(metrics.totalPurchases, currencyCode) : 'Restricted',
      meta: canReadPurchasing ? `${metrics.purchasesCount} posted bill(s)` : 'Permission required',
      metaColor: '#16a34a',
      bg: '#effcf4',
      iconBg: '#d8f7e4',
      iconColor: '#15803d',
      sparkColor: '#22c55e',
      spark: metrics.buckets.map((b) => b.purchases),
      icon: <PurchasingIcon size={20} />
    },
    {
      label: 'Inventory Value',
      value: canReadInventory
        ? formatMoney(inventoryDash?.totalInventoryValue ?? 0, currencyCode)
        : 'Restricted',
      meta: canReadInventory
        ? `${inventoryDash?.stockedProductCount ?? 0} stocked SKU(s) · ${inventoryDash?.activeWarehouseCount ?? 0} WH`
        : 'Permission required',
      metaColor: '#0284c7',
      bg: '#eff6ff',
      iconBg: '#dbeafe',
      iconColor: '#1d4ed8',
      sparkColor: '#3b82f6',
      spark: [4, 5, 5, 6, 7, 8],
      icon: <CatalogIcon size={20} />
    },
    {
      label: 'Receivables (AR)',
      value: canReadSales ? formatMoney(metrics.totalAr, currencyCode) : 'Restricted',
      meta: canReadSales ? `${metrics.openArCount} open invoice(s)` : 'Permission required',
      metaColor: '#d97706',
      bg: '#fff9ee',
      iconBg: '#fef0c7',
      iconColor: '#b45309',
      sparkColor: '#f59e0b',
      spark: [7, 6, 6, 5, 4, 3],
      icon: <DocumentIcon size={20} />
    },
    {
      label: 'Payables (AP)',
      value: canReadPurchasing ? formatMoney(metrics.totalAp, currencyCode) : 'Restricted',
      meta: canReadPurchasing ? `${metrics.openApCount} open bill(s)` : 'Permission required',
      metaColor: '#dc2626',
      bg: '#fef2f4',
      iconBg: '#ffe2e7',
      iconColor: '#be123c',
      sparkColor: '#f43f5e',
      spark: [5, 6, 5, 4, 4, 3],
      icon: <CardPayIcon size={20} />
    }
  ];

  const totalInvValue = inventoryDash?.totalInventoryValue ?? 0;

  return (
    <div>
      {/* Header */}
      <div className="dashboard-header">
        <div>
          <h1 className="dashboard-title">
            {getGreeting()} <span aria-hidden="true">👋</span>
          </h1>
          <p className="dashboard-subtitle">
            Welcome to OpenFlow ERP, {user?.displayName ?? 'User'}. Here&apos;s what&apos;s happening in your business today.
          </p>
        </div>

        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <label htmlFor="dashboard-range" style={{ fontSize: 12, color: 'var(--color-text-muted)', fontWeight: 600 }}>
            Period:
          </label>
          <select
            id="dashboard-range"
            value={rangeDays}
            onChange={(e) => setRangeDays(e.target.value as RangeKey)}
            style={{ borderRadius: 10, padding: '7px 12px', fontWeight: 500 }}
          >
            <option value="30">Last 30 Days</option>
            <option value="90">Last 90 Days</option>
            <option value="365">Last 12 Months</option>
          </select>
        </div>
      </div>

      {/* 5 KPI Cards */}
      <div className="kpi-grid">
        {kpiCards.map((card) => (
          <div key={card.label} className="kpi-card" style={{ background: card.bg }}>
            <div className="kpi-card-top">
              <div className="kpi-icon-badge" style={{ background: card.iconBg, color: card.iconColor }}>
                {card.icon}
              </div>
              <div style={{ minWidth: 0 }}>
                <div className="kpi-label">{card.label}</div>
                <div className="kpi-value">{loading ? '…' : card.value}</div>
              </div>
            </div>
            <div className="kpi-footer">
              <span style={{ color: card.metaColor, fontWeight: 600 }}>{card.meta}</span>
              <svg width="64" height="24" viewBox="0 0 64 24" fill="none" aria-hidden="true">
                <path
                  d={buildSparklinePath(card.spark)}
                  stroke={card.sparkColor}
                  strokeWidth="2"
                  strokeLinecap="round"
                  strokeLinejoin="round"
                />
              </svg>
            </div>
          </div>
        ))}
      </div>

      {/* Charts Row */}
      <div className="charts-grid">
        <div className="card">
          <div className="section-heading">
            <h2>Sales &amp; Purchases Trend</h2>
            <div style={{ display: 'flex', gap: 14, fontSize: 12, fontWeight: 600 }}>
              <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
                <span style={{ width: 10, height: 10, borderRadius: 3, background: '#7c3aed' }} />
                Sales
              </span>
              <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
                <span style={{ width: 10, height: 10, borderRadius: 3, background: '#38bdf8' }} />
                Purchases
              </span>
            </div>
          </div>

          <svg viewBox={`0 0 ${chartGeometry.w} ${chartGeometry.h}`} style={{ width: '100%', height: 'auto', display: 'block' }} role="img" aria-label="Sales and Purchases Trend Chart">
            <defs>
              <linearGradient id="salesFill" x1="0" y1="0" x2="0" y2="1">
                <stop offset="0%" stopColor="#7c3aed" stopOpacity="0.22" />
                <stop offset="100%" stopColor="#7c3aed" stopOpacity="0.01" />
              </linearGradient>
              <linearGradient id="purchFill" x1="0" y1="0" x2="0" y2="1">
                <stop offset="0%" stopColor="#38bdf8" stopOpacity="0.20" />
                <stop offset="100%" stopColor="#38bdf8" stopOpacity="0.01" />
              </linearGradient>
            </defs>

            {[0, 0.25, 0.5, 0.75, 1].map((ratio) => {
              const y = chartGeometry.padT + chartGeometry.innerH * (1 - ratio);
              const val = chartGeometry.maxVal * ratio;
              return (
                <g key={ratio}>
                  <line
                    x1={chartGeometry.padL}
                    y1={y}
                    x2={chartGeometry.w - chartGeometry.padR}
                    y2={y}
                    stroke="#eef0f7"
                    strokeDasharray={ratio === 0 ? undefined : '3 3'}
                  />
                  <text
                    x={chartGeometry.padL - 8}
                    y={y + 4}
                    textAnchor="end"
                    fontSize="10"
                    fill="#94a3b8"
                  >
                    {val >= 1000 ? `${(val / 1000).toFixed(1)}k` : Math.round(val)}
                  </text>
                </g>
              );
            })}

            {chartGeometry.purchArea && <path d={chartGeometry.purchArea} fill="url(#purchFill)" />}
            {chartGeometry.salesArea && <path d={chartGeometry.salesArea} fill="url(#salesFill)" />}
            {chartGeometry.purchLine && (
              <path d={chartGeometry.purchLine} fill="none" stroke="#38bdf8" strokeWidth="2.4" />
            )}
            {chartGeometry.salesLine && (
              <path d={chartGeometry.salesLine} fill="none" stroke="#7c3aed" strokeWidth="2.4" />
            )}

            {chartGeometry.purchPts.map((pt, i) => (
              <circle key={`p-${i}`} cx={pt.x} cy={pt.y} r="3" fill="#ffffff" stroke="#38bdf8" strokeWidth="2" />
            ))}
            {chartGeometry.salesPts.map((pt, i) => (
              <circle key={`s-${i}`} cx={pt.x} cy={pt.y} r="3" fill="#ffffff" stroke="#7c3aed" strokeWidth="2" />
            ))}

            {metrics.buckets.map((b, i) => {
              if (i % 2 !== 0 && i !== metrics.buckets.length - 1) return null;
              const x = chartGeometry.padL + (i / Math.max(1, metrics.buckets.length - 1)) * chartGeometry.innerW;
              return (
                <text key={b.label + i} x={x} y={chartGeometry.h - 6} textAnchor="middle" fontSize="10" fill="#94a3b8">
                  {b.label}
                </text>
              );
            })}
          </svg>
        </div>

        <div className="card">
          <div className="section-heading">
            <h2>Inventory Value by Category</h2>
          </div>

          <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 16, flexWrap: 'wrap' }}>
            <svg width="164" height="164" viewBox="0 0 164 164" role="img" aria-label="Inventory Value by Category Donut Chart">
              <circle cx="82" cy="82" r="58" fill="none" stroke="#eef0f7" strokeWidth="20" />
              {(() => {
                const circumference = 2 * Math.PI * 58;
                let offset = 0;
                return categorySlices.map((slice) => {
                  const len = (slice.percent / 100) * circumference;
                  const el = (
                    <circle
                      key={slice.name}
                      cx="82"
                      cy="82"
                      r="58"
                      fill="none"
                      stroke={slice.color}
                      strokeWidth="20"
                      strokeDasharray={`${Math.max(0, len - 2)} ${circumference}`}
                      strokeDashoffset={-offset}
                      transform="rotate(-90 82 82)"
                    />
                  );
                  offset += len;
                  return el;
                });
              })()}
              <text x="82" y="79" textAnchor="middle" fontSize="15" fontWeight="700" fill="#15142a">
                {canReadInventory ? formatMoney(totalInvValue, currencyCode, true) : '—'}
              </text>
              <text x="82" y="96" textAnchor="middle" fontSize="11" fill="#646681">
                Total Value
              </text>
            </svg>

            <div style={{ flex: 1, minWidth: 160, display: 'flex', flexDirection: 'column', gap: 10 }}>
              {categorySlices.length === 0 ? (
                <span style={{ color: 'var(--color-text-muted)', fontSize: 13 }}>
                  {canReadInventory ? 'No valued stock recorded yet.' : 'Inventory permission required.'}
                </span>
              ) : (
                categorySlices.map((slice) => (
                  <div
                    key={slice.name}
                    style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8, fontSize: 13 }}
                  >
                    <span style={{ display: 'inline-flex', alignItems: 'center', gap: 8, minWidth: 0 }}>
                      <span style={{ width: 10, height: 10, borderRadius: 3, background: slice.color, flexShrink: 0 }} />
                      <span style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                        {slice.name}
                      </span>
                    </span>
                    <span style={{ fontWeight: 700 }}>{slice.percent.toFixed(1)}%</span>
                  </div>
                ))
              )}
            </div>
          </div>
        </div>
      </div>

      {/* Quick Actions */}
      <div className="section-heading">
        <h2>Quick Actions</h2>
      </div>
      <div className="quick-actions-grid">
        <PermissionGate permission="purchasing.orders.manage">
          <Link to="/purchasing/orders" className="quick-action-tile" style={{ background: '#f5f2ff' }}>
            <span className="kpi-icon-badge" style={{ background: '#e9e2ff', color: '#6d28d9' }}>
              <PurchasingIcon size={18} />
            </span>
            <span>Create Purchase Order</span>
          </Link>
        </PermissionGate>

        <PermissionGate permission="inventory.stock.receive">
          <Link to="/inventory/operations" className="quick-action-tile" style={{ background: '#eff6ff' }}>
            <span className="kpi-icon-badge" style={{ background: '#dbeafe', color: '#1d4ed8' }}>
              <InventoryIcon size={18} />
            </span>
            <span>Create Goods Receipt</span>
          </Link>
        </PermissionGate>

        <PermissionGate permission="purchasing.bills.manage">
          <Link to="/purchasing/bills" className="quick-action-tile" style={{ background: '#f3f1ff' }}>
            <span className="kpi-icon-badge" style={{ background: '#e5e0ff', color: '#5b21b6' }}>
              <DocumentIcon size={18} />
            </span>
            <span>Create Purchase Bill</span>
          </Link>
        </PermissionGate>

        <PermissionGate permission="sales.orders.manage">
          <Link to="/sales/orders" className="quick-action-tile" style={{ background: '#fdf2f8' }}>
            <span className="kpi-icon-badge" style={{ background: '#fce7f3', color: '#be185d' }}>
              <SalesIcon size={18} />
            </span>
            <span>Create Sales Order</span>
          </Link>
        </PermissionGate>

        <PermissionGate permission="sales.invoices.manage">
          <Link to="/sales/invoices" className="quick-action-tile" style={{ background: '#effcf8' }}>
            <span className="kpi-icon-badge" style={{ background: '#d1fae5', color: '#047857' }}>
              <DocumentIcon size={18} />
            </span>
            <span>Create Sales Invoice</span>
          </Link>
        </PermissionGate>

        <PermissionGate permission="sales.payments.manage">
          <Link to="/sales/payments" className="quick-action-tile" style={{ background: '#ecfdf5' }}>
            <span className="kpi-icon-badge" style={{ background: '#d1fae5', color: '#15803d' }}>
              <CardPayIcon size={18} />
            </span>
            <span>Record Customer Payment</span>
          </Link>
        </PermissionGate>

        <PermissionGate permission="purchasing.payments.manage">
          <Link to="/purchasing/payments" className="quick-action-tile" style={{ background: '#fef2f4' }}>
            <span className="kpi-icon-badge" style={{ background: '#ffe4e6', color: '#be123c' }}>
              <CardPayIcon size={18} />
            </span>
            <span>Record Supplier Payment</span>
          </Link>
        </PermissionGate>

        <PermissionGate permission="accounting.journals.manage">
          <Link to="/accounting/journals/new" className="quick-action-tile" style={{ background: '#f5f6ff' }}>
            <span className="kpi-icon-badge" style={{ background: '#e0e7ff', color: '#4338ca' }}>
              <AccountingIcon size={18} />
            </span>
            <span>Create Journal Entry</span>
          </Link>
        </PermissionGate>
      </div>

      {/* Modules Grid */}
      <div className="section-heading">
        <h2>Modules</h2>
      </div>
      <div className="modules-grid">
        <PermissionGate anyOf={['catalog.products.read', 'catalog.categories.read', 'catalog.units.read']}>
          <Link to="/catalog/products" className="module-tile">
            <span className="kpi-icon-badge" style={{ background: '#f3e8ff', color: '#7e22ce' }}>
              <CatalogIcon size={20} />
            </span>
            <div style={{ fontWeight: 700 }}>Catalog</div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
              Manage products, categories, and units of measure.
            </div>
          </Link>
        </PermissionGate>

        <PermissionGate anyOf={['inventory.stock.read', 'inventory.warehouses.read']}>
          <Link to="/inventory/dashboard" className="module-tile">
            <span className="kpi-icon-badge" style={{ background: '#e0f2fe', color: '#0369a1' }}>
              <InventoryIcon size={20} />
            </span>
            <div style={{ fontWeight: 700 }}>Inventory</div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
              Track stock, warehouses, and inventory operations.
            </div>
          </Link>
        </PermissionGate>

        <PermissionGate anyOf={['purchasing.suppliers.read', 'purchasing.orders.read', 'purchasing.bills.read', 'purchasing.payments.read']}>
          <Link to="/purchasing/orders" className="module-tile">
            <span className="kpi-icon-badge" style={{ background: '#e0e7ff', color: '#4338ca' }}>
              <PurchasingIcon size={20} />
            </span>
            <div style={{ fontWeight: 700 }}>Purchasing</div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
              Handle suppliers, purchase orders, bills, and payments.
            </div>
          </Link>
        </PermissionGate>

        <PermissionGate anyOf={['sales.customers.read', 'sales.quotations.read', 'sales.orders.read', 'sales.invoices.read', 'sales.payments.read']}>
          <Link to="/sales/orders" className="module-tile">
            <span className="kpi-icon-badge" style={{ background: '#fce7f3', color: '#be185d' }}>
              <SalesIcon size={20} />
            </span>
            <div style={{ fontWeight: 700 }}>Sales</div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
              Manage customers, quotations, orders, invoices, and receipts.
            </div>
          </Link>
        </PermissionGate>

        <PermissionGate anyOf={['accounting.accounts.read', 'accounting.journals.read']}>
          <Link to="/accounting/accounts" className="module-tile">
            <span className="kpi-icon-badge" style={{ background: '#dbeafe', color: '#1d4ed8' }}>
              <AccountingIcon size={20} />
            </span>
            <div style={{ fontWeight: 700 }}>Accounting</div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
              Chart of accounts, journals, ledger, and trial balance.
            </div>
          </Link>
        </PermissionGate>

        <PermissionGate anyOf={['organization.company.read', 'organization.fiscal_calendar.read', 'organization.sequences.read']}>
          <Link to="/organization/settings" className="module-tile">
            <span className="kpi-icon-badge" style={{ background: '#d1fae5', color: '#047857' }}>
              <OrganizationIcon size={20} />
            </span>
            <div style={{ fontWeight: 700 }}>Organization</div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
              Company profile, fiscal calendar, and number sequences.
            </div>
          </Link>
        </PermissionGate>

        <PermissionGate anyOf={['identity.users.read', 'identity.roles.read']}>
          <Link to="/identity/users" className="module-tile">
            <span className="kpi-icon-badge" style={{ background: '#ede9fe', color: '#6d28d9' }}>
              <SecurityIcon size={20} />
            </span>
            <div style={{ fontWeight: 700 }}>Identity &amp; Access</div>
            <div style={{ fontSize: 12, color: 'var(--color-text-muted)' }}>
              Users, roles, and permissions (RBAC).
            </div>
          </Link>
        </PermissionGate>
      </div>
    </div>
  );
}
