import { httpClient } from './httpClient';

export type AssistantMode = 'Hybrid' | 'Lite' | 'Smart';

export type AiResponseType =
  | 0
  | 1
  | 2
  | 3
  | 4
  | 'Text'
  | 'Metric'
  | 'Table'
  | 'List'
  | 'Chart';

export interface AiMetricData {
  label: string;
  value: string;
  subtext?: string | null;
  unit?: string | null;
}

export interface AiTableData {
  columns: string[];
  rows: string[][];
  totalCount: number;
  rowLinks?: (string | null)[] | null;
}

export interface AiListData {
  items: string[];
}

export interface AiChartPoint {
  label: string;
  value: number;
}

export interface AiChartData {
  title: string;
  seriesLabel: string;
  points: AiChartPoint[];
}

export interface AiResponseData {
  type: AiResponseType;
  summary: string;
  metric?: AiMetricData | null;
  table?: AiTableData | null;
  list?: AiListData | null;
  chart?: AiChartData | null;
  actionUrl?: string | null;
  actionLabel?: string | null;
}

export interface AiResponse {
  success: boolean;
  mode: string;
  provider: string;
  confidence: number;
  moduleId?: string | null;
  intentId?: string | null;
  data: AiResponseData;
  elapsedMs: number;
  warning?: string | null;
}

export interface AskAssistantRequest {
  question: string;
  mode?: AssistantMode;
}

export interface AssistantIntentCapabilityDto {
  intentId: string;
  description: string;
  requiredPermission?: string | null;
  exampleQuestions: string[];
}

export interface AssistantModuleCapabilityDto {
  moduleId: string;
  moduleName: string;
  isEnabled: boolean;
  description?: string | null;
  supportedIntents?: AssistantIntentCapabilityDto[];
  exampleQuestions?: string[];
}

export interface AssistantCapabilitiesDto {
  defaultMode?: AssistantMode;
  supportedModes?: AssistantMode[];
  localModelAvailable: boolean;
  localModelName?: string | null;
  localModelStatus?: string | null;
  enabledModulesCount?: number;
  modules: AssistantModuleCapabilityDto[];
  exampleQuestions?: string[];
}

export function askAssistant(
  request: AskAssistantRequest,
  signal?: AbortSignal
): Promise<AiResponse> {
  return httpClient.request<AiResponse>('/api/assistant/query', {
    method: 'POST',
    body: JSON.stringify(request),
    signal
  });
}

export function getAssistantCapabilities(
  signal?: AbortSignal
): Promise<AssistantCapabilitiesDto> {
  return httpClient.request<AssistantCapabilitiesDto>('/api/assistant/capabilities', {
    method: 'GET',
    signal
  });
}
