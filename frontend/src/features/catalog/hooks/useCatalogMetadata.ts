import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  CatalogListParams,
  createCategory,
  createUnit,
  deactivateCategory,
  deactivateUnit,
  getCategories,
  getUnits,
  updateCategory,
  updateUnit
} from '../../../api/catalogMetadataApi';
import {
  CreateCategoryRequest,
  CreateUnitOfMeasureRequest,
  UpdateCategoryRequest,
  UpdateUnitOfMeasureRequest
} from '../../../api/catalogTypes';

export const catalogMetadataKeys = {
  all: ['catalog-metadata'] as const,
  categoriesAll: ['catalog-metadata', 'categories'] as const,
  categories: (params: CatalogListParams) =>
    ['catalog-metadata', 'categories', 'list', params] as const,
  categoryLookup: ['catalog-metadata', 'categories', 'lookup'] as const,
  unitsAll: ['catalog-metadata', 'units'] as const,
  units: (params: CatalogListParams) => ['catalog-metadata', 'units', 'list', params] as const
};

export function useCategoriesQuery(params: CatalogListParams) {
  return useQuery({
    queryKey: catalogMetadataKeys.categories(params),
    queryFn: ({ signal }) => getCategories(params, signal)
  });
}

export function useAllCategoriesLookupQuery(enabled = true) {
  return useQuery({
    queryKey: catalogMetadataKeys.categoryLookup,
    queryFn: ({ signal }) => getCategories({ page: 1, pageSize: 200 }, signal),
    enabled
  });
}

export function useCreateCategoryMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateCategoryRequest) => createCategory(req),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: catalogMetadataKeys.categoriesAll });
    }
  });
}

export function useUpdateCategoryMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: UpdateCategoryRequest }) =>
      updateCategory(id, req),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: catalogMetadataKeys.categoriesAll });
    }
  });
}

export function useDeactivateCategoryMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => deactivateCategory(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: catalogMetadataKeys.categoriesAll });
    }
  });
}

export function useUnitsQuery(params: CatalogListParams) {
  return useQuery({
    queryKey: catalogMetadataKeys.units(params),
    queryFn: ({ signal }) => getUnits(params, signal)
  });
}

export function useCreateUnitMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (req: CreateUnitOfMeasureRequest) => createUnit(req),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: catalogMetadataKeys.unitsAll });
    }
  });
}

export function useUpdateUnitMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, req }: { id: string; req: UpdateUnitOfMeasureRequest }) =>
      updateUnit(id, req),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: catalogMetadataKeys.unitsAll });
    }
  });
}

export function useDeactivateUnitMutation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => deactivateUnit(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: catalogMetadataKeys.unitsAll });
    }
  });
}
