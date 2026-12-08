import { httpClient } from './httpClient';

export type SequenceResetPolicy = 'None' | 'Yearly';
export type SequenceResetPolicyValue = 0 | 1;

export interface NumberSequenceDto {
  id: string;
  documentType: string;
  prefix: string;
  nextNumber: number;
  paddingLength: number;
  resetPolicy: SequenceResetPolicy | string;
  lastResetYear: number | null;
}

export interface CreateNumberSequenceRequest {
  documentType: string;
  prefix: string;
  startingNumber: number;
  paddingLength: number;
  resetPolicy: SequenceResetPolicyValue;
}

export interface UpdateNumberSequenceRequest {
  prefix: string;
  paddingLength: number;
  resetPolicy: SequenceResetPolicyValue;
}

export interface AllocateNumberRequest {
  documentDate?: string | null;
}

export interface AllocatedDocumentNumber {
  documentType: string;
  formattedNumber: string;
  sequenceValue: number;
}

export function getNumberSequences(signal?: AbortSignal): Promise<NumberSequenceDto[]> {
  return httpClient.request<NumberSequenceDto[]>('/api/organization/number-sequences', { signal });
}

export function createNumberSequence(req: CreateNumberSequenceRequest): Promise<NumberSequenceDto> {
  return httpClient.request<NumberSequenceDto>('/api/organization/number-sequences', {
    method: 'POST',
    body: JSON.stringify(req)
  });
}

export function updateNumberSequence(
  documentType: string,
  req: UpdateNumberSequenceRequest
): Promise<NumberSequenceDto> {
  return httpClient.request<NumberSequenceDto>(
    `/api/organization/number-sequences/${encodeURIComponent(documentType)}`,
    {
      method: 'PUT',
      body: JSON.stringify(req)
    }
  );
}

export function allocateNextNumber(
  documentType: string,
  req?: AllocateNumberRequest
): Promise<AllocatedDocumentNumber> {
  return httpClient.request<AllocatedDocumentNumber>(
    `/api/organization/number-sequences/${encodeURIComponent(documentType)}/allocate`,
    {
      method: 'POST',
      body: JSON.stringify(req ?? {})
    }
  );
}
