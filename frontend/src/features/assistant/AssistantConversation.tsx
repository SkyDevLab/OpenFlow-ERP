import { FormEvent, KeyboardEvent, useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useMutation, useQuery } from '@tanstack/react-query';
import {
  AiChartData,
  AiListData,
  AiMetricData,
  AiResponse,
  AiResponseType,
  AiTableData,
  AssistantCapabilitiesDto,
  AssistantMode,
  askAssistant,
  getAssistantCapabilities
} from '../../api/assistantApi';
import { ApiError } from '../../api/types';
import { usePermission } from '../../auth/usePermission';
import { ErrorState } from '../../components/ErrorState';
import { LoadingState } from '../../components/LoadingState';

const MODES: readonly AssistantMode[] = ['Hybrid', 'Lite', 'Smart'];

export interface AssistantConversationProps {
  compact?: boolean;
  onNavigate?: (url: string) => void;
}

interface ChatMessage {
  id: string;
  role: 'user' | 'assistant';
  text: string;
  timestamp: string;
  response?: AiResponse;
  error?: string;
  retryQuestion?: string;
}

function createMessageId(): string {
  return `${Date.now()}-${Math.random().toString(36).slice(2, 9)}`;
}

function formatTime(date = new Date()): string {
  return date.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
}

function normalizeResponseType(
  type: AiResponseType
): 'Text' | 'Metric' | 'Table' | 'List' | 'Chart' {
  switch (type) {
    case 1:
    case 'Metric':
      return 'Metric';
    case 2:
    case 'Table':
      return 'Table';
    case 3:
    case 'List':
      return 'List';
    case 4:
    case 'Chart':
      return 'Chart';
    case 0:
    case 'Text':
    default:
      return 'Text';
  }
}

function formatConfidence(confidence: number): string {
  const pct = confidence <= 1 ? Math.round(confidence * 100) : Math.round(confidence);
  return `${Math.max(0, Math.min(100, pct))}%`;
}

function formatChartValue(value: number): string {
  if (Math.abs(value) >= 1_000_000) {
    return `${(value / 1_000_000).toFixed(1)}M`;
  }
  if (Math.abs(value) >= 1_000) {
    return `${(value / 1_000).toFixed(1)}K`;
  }
  return Number.isInteger(value) ? String(value) : value.toFixed(2);
}

function extractSuggestedQuestions(
  capabilities: AssistantCapabilitiesDto | undefined,
  hasPermission: (code: string) => boolean
): string[] {
  if (!capabilities) {
    return [];
  }

  const seen = new Set<string>();
  const questions: string[] = [];

  const addQuestion = (q: string) => {
    const trimmed = q.trim();
    if (trimmed && !seen.has(trimmed)) {
      seen.add(trimmed);
      questions.push(trimmed);
    }
  };

  for (const mod of capabilities.modules ?? []) {
    if (mod.isEnabled === false) {
      continue;
    }

    for (const intent of mod.supportedIntents ?? []) {
      if (intent.requiredPermission && !hasPermission(intent.requiredPermission)) {
        continue;
      }
      for (const q of intent.exampleQuestions ?? []) {
        addQuestion(q);
      }
    }

    for (const q of mod.exampleQuestions ?? []) {
      addQuestion(q);
    }
  }

  if (questions.length === 0) {
    for (const q of capabilities.exampleQuestions ?? []) {
      addQuestion(q);
    }
  }

  return questions.slice(0, 8);
}

function MetricBlock({ metric }: { metric: AiMetricData }) {
  return (
    <div
      className="kpi-card"
      style={{
        background: 'var(--color-surface-muted)',
        marginTop: 12,
        maxWidth: 360
      }}
    >
      <div className="kpi-label">{metric.label}</div>
      <div className="kpi-value" style={{ display: 'flex', alignItems: 'baseline', gap: 6 }}>
        <span>{metric.value}</span>
        {metric.unit && (
          <span
            style={{
              fontSize: 13,
              fontWeight: 500,
              color: 'var(--color-text-muted)'
            }}
          >
            {metric.unit}
          </span>
        )}
      </div>
      {metric.subtext && (
        <div style={{ fontSize: 12.5, color: 'var(--color-text-muted)' }}>{metric.subtext}</div>
      )}
    </div>
  );
}

function TableBlock({
  table,
  onNavigate
}: {
  table: AiTableData;
  onNavigate: (url: string) => void;
}) {
  if (!table.columns.length) {
    return null;
  }

  return (
    <div
      style={{
        marginTop: 12,
        border: '1px solid var(--color-border)',
        borderRadius: 'var(--radius-sm)',
        overflow: 'hidden',
        background: 'var(--color-surface)'
      }}
    >
      <div style={{ overflowX: 'auto' }}>
        <table style={{ width: '100%', minWidth: 360 }}>
          <thead>
            <tr style={{ background: 'var(--color-surface-muted)' }}>
              {table.columns.map((col, idx) => (
                <th
                  key={`${col}-${idx}`}
                  style={{
                    textAlign: 'left',
                    padding: '10px 12px',
                    borderBottom: '1px solid var(--color-border)',
                    whiteSpace: 'nowrap'
                  }}
                >
                  {col}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {table.rows.length === 0 ? (
              <tr>
                <td
                  colSpan={table.columns.length}
                  style={{
                    padding: '14px 12px',
                    textAlign: 'center',
                    color: 'var(--color-text-muted)'
                  }}
                >
                  No matching rows found.
                </td>
              </tr>
            ) : (
              table.rows.map((row, rowIdx) => {
                const rowLink = table.rowLinks?.[rowIdx];
                const isClickable = typeof rowLink === 'string' && rowLink.trim().length > 0;

                return (
                  <tr
                    key={rowIdx}
                    className={isClickable ? 'assistant-table-row-clickable' : undefined}
                    tabIndex={isClickable ? 0 : undefined}
                    role={isClickable ? 'link' : undefined}
                    title={isClickable ? 'Open record' : undefined}
                    onClick={isClickable ? () => onNavigate(rowLink) : undefined}
                    onKeyDown={
                      isClickable
                        ? (e) => {
                            if (e.key === 'Enter' || e.key === ' ') {
                              e.preventDefault();
                              onNavigate(rowLink);
                            }
                          }
                        : undefined
                    }
                    style={{
                      borderBottom:
                        rowIdx < table.rows.length - 1 ? '1px solid var(--color-border)' : 'none'
                    }}
                  >
                    {table.columns.map((_, colIdx) => (
                      <td
                        key={colIdx}
                        style={{
                          padding: '9px 12px',
                          fontSize: 13.5,
                          color: isClickable && colIdx === 0 ? 'var(--color-primary)' : 'var(--color-text)',
                          fontWeight: isClickable && colIdx === 0 ? 500 : undefined
                        }}
                      >
                        {row[colIdx] ?? '—'}
                      </td>
                    ))}
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      </div>
      <div
        style={{
          padding: '8px 12px',
          background: 'var(--color-surface-muted)',
          borderTop: '1px solid var(--color-border)',
          fontSize: 12,
          color: 'var(--color-text-muted)',
          display: 'flex',
          justifyContent: 'space-between',
          gap: 8,
          flexWrap: 'wrap'
        }}
      >
        <span>
          Showing {table.rows.length} {table.rows.length === 1 ? 'row' : 'rows'}
        </span>
        <span>Total records: {table.totalCount}</span>
      </div>
    </div>
  );
}

function ListBlock({ list }: { list: AiListData }) {
  if (!list.items.length) {
    return null;
  }

  return (
    <ul
      style={{
        margin: '12px 0 0',
        padding: '10px 14px 10px 28px',
        background: 'var(--color-surface-muted)',
        borderRadius: 'var(--radius-sm)',
        border: '1px solid var(--color-border)',
        display: 'flex',
        flexDirection: 'column',
        gap: 6
      }}
    >
      {list.items.map((item, idx) => (
        <li key={idx} style={{ fontSize: 13.5, color: 'var(--color-text)' }}>
          {item}
        </li>
      ))}
    </ul>
  );
}

function ChartBlock({ chart }: { chart: AiChartData }) {
  const points = chart.points ?? [];
  if (points.length === 0) {
    return null;
  }

  const maxVal = Math.max(...points.map((p) => Math.max(0, p.value)), 1);
  const svgWidth = Math.max(460, points.length * 76 + 60);
  const svgHeight = 220;
  const paddingLeft = 44;
  const paddingRight = 20;
  const paddingTop = 24;
  const paddingBottom = 46;
  const chartWidth = svgWidth - paddingLeft - paddingRight;
  const chartHeight = svgHeight - paddingTop - paddingBottom;
  const slotWidth = chartWidth / points.length;
  const barWidth = Math.min(44, Math.max(18, slotWidth * 0.56));

  return (
    <div
      style={{
        marginTop: 12,
        padding: 14,
        borderRadius: 'var(--radius-sm)',
        border: '1px solid var(--color-border)',
        background: 'var(--color-surface-muted)'
      }}
    >
      <div
        style={{
          display: 'flex',
          justifyContent: 'space-between',
          alignItems: 'center',
          gap: 8,
          marginBottom: 8,
          flexWrap: 'wrap'
        }}
      >
        <div style={{ fontWeight: 600, fontSize: 13.5 }}>{chart.title}</div>
        {chart.seriesLabel && <span className="badge">{chart.seriesLabel}</span>}
      </div>

      <div style={{ width: '100%', overflowX: 'auto' }}>
        <svg
          viewBox={`0 0 ${svgWidth} ${svgHeight}`}
          role="img"
          aria-label={chart.title}
          style={{ width: '100%', height: 'auto', minWidth: 320, display: 'block' }}
        >
          <line
            x1={paddingLeft}
            y1={paddingTop + chartHeight}
            x2={svgWidth - paddingRight}
            y2={paddingTop + chartHeight}
            stroke="var(--color-border)"
            strokeWidth="1.5"
          />
          <line
            x1={paddingLeft}
            y1={paddingTop + chartHeight / 2}
            x2={svgWidth - paddingRight}
            y2={paddingTop + chartHeight / 2}
            stroke="var(--color-border)"
            strokeDasharray="3 3"
            strokeWidth="1"
          />
          <text
            x={paddingLeft - 6}
            y={paddingTop + chartHeight / 2 + 4}
            textAnchor="end"
            fontSize="10"
            fill="var(--color-text-muted)"
          >
            {formatChartValue(maxVal / 2)}
          </text>
          <text
            x={paddingLeft - 6}
            y={paddingTop + 6}
            textAnchor="end"
            fontSize="10"
            fill="var(--color-text-muted)"
          >
            {formatChartValue(maxVal)}
          </text>

          {points.map((point, idx) => {
            const safeValue = Math.max(0, point.value);
            const barHeight = (safeValue / maxVal) * chartHeight;
            const x = paddingLeft + idx * slotWidth + (slotWidth - barWidth) / 2;
            const y = paddingTop + chartHeight - barHeight;
            const label =
              point.label.length > 11 ? `${point.label.slice(0, 10)}…` : point.label;

            return (
              <g key={`${point.label}-${idx}`}>
                <rect
                  x={x}
                  y={y}
                  width={barWidth}
                  height={Math.max(2, barHeight)}
                  rx={5}
                  fill="var(--color-primary)"
                  opacity={0.9}
                >
                  <title>{`${point.label}: ${point.value}`}</title>
                </rect>
                <text
                  x={x + barWidth / 2}
                  y={Math.max(12, y - 5)}
                  textAnchor="middle"
                  fontSize="10.5"
                  fontWeight="600"
                  fill="var(--color-text)"
                >
                  {formatChartValue(point.value)}
                </text>
                <text
                  x={x + barWidth / 2}
                  y={paddingTop + chartHeight + 16}
                  textAnchor="middle"
                  fontSize="10.5"
                  fill="var(--color-text-muted)"
                >
                  {label}
                </text>
              </g>
            );
          })}
        </svg>
      </div>
    </div>
  );
}

function AssistantResponseContent({
  response,
  onNavigate
}: {
  response: AiResponse;
  onNavigate: (url: string) => void;
}) {
  const { data } = response;
  const responseType = normalizeResponseType(data.type);
  const actionUrl = typeof data.actionUrl === 'string' && data.actionUrl.trim().length > 0
    ? data.actionUrl.trim()
    : null;

  return (
    <div>
      {!response.success && (
        <div
          style={{
            marginBottom: 10,
            padding: '8px 10px',
            borderRadius: 'var(--radius-sm)',
            background: 'var(--color-warning-soft)',
            border: '1px solid #fde68a',
            color: 'var(--color-warning)',
            fontSize: 12.5,
            fontWeight: 600
          }}
        >
          Question could not be answered completely. Try rephrasing or picking a suggested question below.
        </div>
      )}

      {response.warning && (
        <div
          role="status"
          style={{
            marginBottom: 10,
            padding: '8px 10px',
            borderRadius: 'var(--radius-sm)',
            background: 'var(--color-warning-soft)',
            border: '1px solid #fde68a',
            color: 'var(--color-warning)',
            fontSize: 12.5
          }}
        >
          <strong>Fallback notice:</strong> {response.warning}
        </div>
      )}

      <div style={{ whiteSpace: 'pre-wrap', lineHeight: 1.55, fontSize: 14 }}>{data.summary}</div>

      {(responseType === 'Metric' || data.metric) && data.metric && (
        <MetricBlock metric={data.metric} />
      )}
      {(responseType === 'Table' || data.table) && data.table && (
        <TableBlock table={data.table} onNavigate={onNavigate} />
      )}
      {(responseType === 'List' || data.list) && data.list && <ListBlock list={data.list} />}
      {(responseType === 'Chart' || data.chart) && data.chart && (
        <ChartBlock chart={data.chart} />
      )}

      {actionUrl && (
        <div style={{ marginTop: 12 }}>
          <button
            type="button"
            className="btn btn-primary"
            style={{ padding: '6px 12px', fontSize: 12.5 }}
            onClick={() => onNavigate(actionUrl)}
          >
            {data.actionLabel ?? 'Open in ERP'} →
          </button>
        </div>
      )}

      <div
        style={{
          marginTop: 12,
          paddingTop: 10,
          borderTop: '1px solid var(--color-border)',
          display: 'flex',
          flexWrap: 'wrap',
          gap: 6,
          alignItems: 'center'
        }}
      >
        <span className="badge">Mode: {response.mode}</span>
        <span className="badge">Provider: {response.provider}</span>
        <span className="badge">Confidence: {formatConfidence(response.confidence)}</span>
        <span className="badge">{response.elapsedMs} ms</span>
        {response.moduleId && <span className="badge">Module: {response.moduleId}</span>}
      </div>
    </div>
  );
}

export function AssistantConversation({ compact = false, onNavigate }: AssistantConversationProps) {
  const { hasPermission } = usePermission();
  const navigate = useNavigate();
  const [mode, setMode] = useState<AssistantMode>('Hybrid');
  const [input, setInput] = useState('');
  const [messages, setMessages] = useState<ChatMessage[]>([]);
  const threadEndRef = useRef<HTMLDivElement | null>(null);

  const handleNavigate = (url: string) => {
    if (onNavigate) {
      onNavigate(url);
    } else {
      navigate(url);
    }
  };

  const capabilitiesQuery = useQuery({
    queryKey: ['assistant', 'capabilities'],
    queryFn: ({ signal }) => getAssistantCapabilities(signal)
  });

  useEffect(() => {
    if (capabilitiesQuery.data?.defaultMode) {
      setMode(capabilitiesQuery.data.defaultMode);
    }
  }, [capabilitiesQuery.data?.defaultMode]);

  const askMutation = useMutation({
    mutationFn: ({ question, selectedMode }: { question: string; selectedMode: AssistantMode }) =>
      askAssistant({ question, mode: selectedMode }),
    onSuccess: (response) => {
      setMessages((prev) => [
        ...prev,
        {
          id: createMessageId(),
          role: 'assistant',
          text: response.data.summary,
          timestamp: formatTime(),
          response
        }
      ]);
    },
    onError: (err, variables) => {
      const message =
        err instanceof ApiError
          ? err.detail || err.title
          : err instanceof Error
            ? err.message
            : 'Failed to reach the AI assistant.';
      setMessages((prev) => [
        ...prev,
        {
          id: createMessageId(),
          role: 'assistant',
          text: message,
          timestamp: formatTime(),
          error: message,
          retryQuestion: variables.question
        }
      ]);
    }
  });

  useEffect(() => {
    threadEndRef.current?.scrollIntoView({ behavior: 'smooth', block: 'end' });
  }, [messages, askMutation.isPending]);

  const suggestedQuestions = useMemo(
    () => extractSuggestedQuestions(capabilitiesQuery.data, hasPermission),
    [capabilitiesQuery.data, hasPermission]
  );

  const enabledModulesCount = useMemo(() => {
    if (!capabilitiesQuery.data) {
      return 0;
    }
    return (
      capabilitiesQuery.data.enabledModulesCount ??
      capabilitiesQuery.data.modules.filter((m) => m.isEnabled).length
    );
  }, [capabilitiesQuery.data]);

  const localModelStatus = useMemo(() => {
    const cap = capabilitiesQuery.data;
    if (!cap) {
      return 'Checking model...';
    }
    if (cap.localModelStatus) {
      return cap.localModelStatus;
    }
    return cap.localModelAvailable
      ? cap.localModelName
        ? `Local LLM: ${cap.localModelName}`
        : 'Local LLM Ready'
      : 'Local LLM Offline';
  }, [capabilitiesQuery.data]);

  const submitQuestion = (rawQuestion: string) => {
    const trimmed = rawQuestion.trim();
    if (!trimmed || askMutation.isPending) {
      return;
    }

    setMessages((prev) => [
      ...prev,
      {
        id: createMessageId(),
        role: 'user',
        text: trimmed,
        timestamp: formatTime()
      }
    ]);
    setInput('');
    askMutation.mutate({ question: trimmed, selectedMode: mode });
  };

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault();
    submitQuestion(input);
  };

  const handleKeyDown = (event: KeyboardEvent<HTMLTextAreaElement>) => {
    if (event.key === 'Enter' && !event.shiftKey) {
      event.preventDefault();
      submitQuestion(input);
    }
  };

  return (
    <div
      style={{
        display: 'flex',
        flexDirection: 'column',
        gap: compact ? 10 : 16,
        flex: 1,
        minHeight: 0
      }}
    >
      <div
        style={{
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 10,
          flexWrap: 'wrap'
        }}
      >
        <div
          className="badge"
          style={{
            padding: compact ? '4px 10px' : '6px 12px',
            background: 'var(--color-surface)',
            border: '1px solid var(--color-border)',
            color: 'var(--color-text)',
            gap: 8,
            fontSize: compact ? 11.5 : undefined
          }}
          title="Enabled modules and local model status"
        >
          <span>
            {capabilitiesQuery.isLoading
              ? 'Loading capabilities...'
              : `${enabledModulesCount} ${enabledModulesCount === 1 ? 'module' : 'modules'} enabled`}
          </span>
          <span style={{ color: 'var(--color-border)' }}>•</span>
          <span
            style={{
              color: capabilitiesQuery.data?.localModelAvailable
                ? 'var(--color-success)'
                : 'var(--color-text-muted)'
            }}
          >
            {localModelStatus}
          </span>
        </div>

        <div
          role="group"
          aria-label="Assistant mode"
          style={{
            display: 'inline-flex',
            padding: 3,
            borderRadius: 'var(--radius-sm)',
            background: 'var(--color-surface-muted)',
            border: '1px solid var(--color-border)',
            gap: 2
          }}
        >
          {MODES.map((m) => {
            const active = mode === m;
            return (
              <button
                key={m}
                type="button"
                aria-pressed={active}
                onClick={() => setMode(m)}
                style={{
                  padding: compact ? '4px 9px' : '5px 11px',
                  borderRadius: 6,
                  border: 'none',
                  cursor: 'pointer',
                  fontSize: compact ? 12 : 12.5,
                  fontWeight: 600,
                  background: active ? 'var(--color-primary)' : 'transparent',
                  color: active ? '#ffffff' : 'var(--color-text-muted)',
                  transition: 'background-color 0.15s ease, color 0.15s ease'
                }}
              >
                {m}
              </button>
            );
          })}
        </div>
      </div>

      {capabilitiesQuery.isLoading && <LoadingState label="Loading assistant capabilities..." />}

      {capabilitiesQuery.isError && (
        <ErrorState
          title="Unable to load assistant capabilities"
          message={
            capabilitiesQuery.error instanceof Error
              ? capabilitiesQuery.error.message
              : 'Failed to load capabilities.'
          }
          onRetry={() => void capabilitiesQuery.refetch()}
        />
      )}

      {suggestedQuestions.length > 0 && (
        <div
          className="card"
          style={{
            padding: compact ? '10px 12px' : '12px 16px',
            display: 'flex',
            flexDirection: 'column',
            gap: compact ? 6 : 8
          }}
        >
          <div
            style={{
              display: 'flex',
              justifyContent: 'space-between',
              alignItems: 'center',
              gap: 8
            }}
          >
            <span
              style={{
                fontSize: 11.5,
                fontWeight: 600,
                textTransform: 'uppercase',
                letterSpacing: '0.03em',
                color: 'var(--color-text-muted)'
              }}
            >
              Suggested questions
            </span>
            {messages.length > 0 && (
              <button
                type="button"
                className="btn"
                style={{ padding: '4px 10px', fontSize: 12 }}
                onClick={() => setMessages([])}
                disabled={askMutation.isPending}
              >
                Clear conversation
              </button>
            )}
          </div>
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: compact ? 6 : 8 }}>
            {suggestedQuestions.map((question) => (
              <button
                key={question}
                type="button"
                className="btn"
                disabled={askMutation.isPending}
                onClick={() => submitQuestion(question)}
                style={{
                  padding: compact ? '4px 10px' : '6px 12px',
                  fontSize: compact ? 12 : 12.5,
                  borderRadius: 999,
                  background: 'var(--color-primary-soft)',
                  borderColor: 'transparent',
                  color: 'var(--color-primary)'
                }}
              >
                {question}
              </button>
            ))}
          </div>
        </div>
      )}

      <div
        className="card"
        style={{
          flex: 1,
          display: 'flex',
          flexDirection: 'column',
          gap: compact ? 10 : 14,
          minHeight: compact ? 220 : 360,
          padding: 0,
          overflow: 'hidden'
        }}
      >
        <div
          style={{
            flex: 1,
            overflowY: 'auto',
            padding: compact ? 12 : 18,
            display: 'flex',
            flexDirection: 'column',
            gap: compact ? 12 : 14
          }}
        >
          {messages.length === 0 && !askMutation.isPending && (
            <div
              style={{
                margin: 'auto',
                textAlign: 'center',
                maxWidth: 480,
                padding: compact ? '16px 12px' : '28px 16px',
                color: 'var(--color-text-muted)'
              }}
            >
              <div
                style={{
                  width: 44,
                  height: 44,
                  borderRadius: 12,
                  margin: '0 auto 12px',
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'center',
                  background: 'var(--color-primary-soft)',
                  color: 'var(--color-primary)',
                  fontWeight: 700,
                  fontSize: 18
                }}
              >
                AI
              </div>
              <div style={{ fontWeight: 600, fontSize: 15, color: 'var(--color-text)' }}>
                Ask anything about your ERP data
              </div>
              <p style={{ margin: '6px 0 0', fontSize: 13.5 }}>
                Query inventory levels, sales performance, purchasing, or accounting metrics in{' '}
                <strong>{mode}</strong> mode.
              </p>
            </div>
          )}

          {messages.map((msg) => {
            const isUser = msg.role === 'user';
            return (
              <div
                key={msg.id}
                style={{
                  display: 'flex',
                  flexDirection: 'column',
                  alignItems: isUser ? 'flex-end' : 'flex-start'
                }}
              >
                <div
                  style={{
                    maxWidth: isUser
                      ? compact
                        ? '85%'
                        : 'min(78%, 560px)'
                      : compact
                        ? '100%'
                        : 'min(92%, 780px)',
                    width:
                      !isUser && (msg.response?.data.table || msg.response?.data.chart)
                        ? '100%'
                        : undefined,
                    padding: compact ? '10px 12px' : '12px 15px',
                    borderRadius: isUser ? '14px 14px 4px 14px' : '14px 14px 14px 4px',
                    background: isUser
                      ? 'linear-gradient(135deg, #6347f5, #7c3aed)'
                      : 'var(--color-surface)',
                    color: isUser ? '#ffffff' : 'var(--color-text)',
                    border: isUser ? 'none' : '1px solid var(--color-border)',
                    boxShadow: 'var(--shadow-card)'
                  }}
                >
                  {isUser ? (
                    <div style={{ whiteSpace: 'pre-wrap', fontSize: 14 }}>{msg.text}</div>
                  ) : msg.error ? (
                    <div className="alert-error" role="alert">
                      <div style={{ fontWeight: 600, marginBottom: 4 }}>Request failed</div>
                      <div>{msg.error}</div>
                      {msg.retryQuestion && (
                        <button
                          type="button"
                          className="btn"
                          style={{ marginTop: 8 }}
                          onClick={() => submitQuestion(msg.retryQuestion!)}
                          disabled={askMutation.isPending}
                        >
                          Retry question
                        </button>
                      )}
                    </div>
                  ) : msg.response ? (
                    <AssistantResponseContent
                      response={msg.response}
                      onNavigate={handleNavigate}
                    />
                  ) : (
                    <div>{msg.text}</div>
                  )}
                </div>
                <span
                  style={{
                    fontSize: 11,
                    color: 'var(--color-text-muted)',
                    marginTop: 4,
                    padding: '0 4px'
                  }}
                >
                  {isUser ? 'You' : 'Assistant'} • {msg.timestamp}
                </span>
              </div>
            );
          })}

          {askMutation.isPending && (
            <div style={{ display: 'flex', alignItems: 'flex-start' }}>
              <div
                role="status"
                aria-live="polite"
                style={{
                  padding: '12px 16px',
                  borderRadius: '14px 14px 14px 4px',
                  background: 'var(--color-surface-muted)',
                  border: '1px solid var(--color-border)',
                  color: 'var(--color-text-muted)',
                  fontSize: 13.5
                }}
              >
                Analyzing your question in {mode} mode...
              </div>
            </div>
          )}

          <div ref={threadEndRef} />
        </div>

        <form
          onSubmit={handleSubmit}
          style={{
            padding: compact ? '10px 12px' : '12px 16px',
            borderTop: '1px solid var(--color-border)',
            background: 'var(--color-surface-muted)',
            display: 'flex',
            gap: 10,
            alignItems: 'flex-end',
            flexWrap: 'wrap'
          }}
        >
          <textarea
            value={input}
            onChange={(e) => setInput(e.target.value)}
            onKeyDown={handleKeyDown}
            placeholder="Ask a question (Enter to send, Shift+Enter for new line)..."
            aria-label="Ask the OpenFlow AI Assistant"
            rows={1}
            disabled={askMutation.isPending}
            style={{
              flex: '1 1 200px',
              resize: 'none',
              minHeight: 40,
              maxHeight: 120,
              lineHeight: 1.4,
              background: 'var(--color-surface)'
            }}
          />
          <button
            type="submit"
            className="btn btn-primary"
            disabled={askMutation.isPending || !input.trim()}
            style={{ minHeight: 40, padding: '8px 16px' }}
          >
            {askMutation.isPending ? 'Thinking...' : 'Ask'}
          </button>
        </form>
      </div>
    </div>
  );
}
