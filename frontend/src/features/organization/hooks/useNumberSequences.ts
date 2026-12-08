import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  AllocateNumberRequest,
  allocateNextNumber,
  CreateNumberSequenceRequest,
  createNumberSequence,
  getNumberSequences,
  UpdateNumberSequenceRequest,
  updateNumberSequence
} from '../../../api/organizationSequencesApi';

export const numberSequenceKeys = {
  all: ['organization', 'number-sequences'] as const
};

export function useNumberSequencesQuery(enabled = true) {
  return useQuery({
    queryKey: numberSequenceKeys.all,
    queryFn: ({ signal }) => getNumberSequences(signal),
    enabled
  });
}

export function useCreateNumberSequenceMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateNumberSequenceRequest) => createNumberSequence(req),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: numberSequenceKeys.all });
    }
  });
}

export function useUpdateNumberSequenceMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      documentType,
      request
    }: {
      documentType: string;
      request: UpdateNumberSequenceRequest;
    }) => updateNumberSequence(documentType, request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: numberSequenceKeys.all });
    }
  });
}

export function useAllocateNextNumberMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({
      documentType,
      request
    }: {
      documentType: string;
      request?: AllocateNumberRequest;
    }) => allocateNextNumber(documentType, request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: numberSequenceKeys.all });
    }
  });
}
