export interface CategoryDto {
  id: string;
  name: string;
  description: string | null;
  parentCategoryId: string | null;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface CreateCategoryRequest {
  name: string;
  description: string | null;
  parentCategoryId: string | null;
}

export interface UpdateCategoryRequest {
  name: string;
  description: string | null;
  parentCategoryId: string | null;
}

export interface UnitOfMeasureDto {
  id: string;
  name: string;
  abbreviation: string;
  precision: number;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface CreateUnitOfMeasureRequest {
  name: string;
  abbreviation: string;
  precision: number;
}

export interface UpdateUnitOfMeasureRequest {
  name: string;
  abbreviation: string;
  precision: number;
}

export interface CatalogProductDto {
  id: string;
  sku: string;
  name: string;
  description: string | null;
  categoryId: string;
  unitOfMeasureId: string;
  isActive: boolean;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

export interface CreateProductRequest {
  sku: string;
  name: string;
  description: string | null;
  categoryId: string;
  unitOfMeasureId: string;
}

export interface UpdateProductRequest {
  sku: string;
  name: string;
  description: string | null;
  categoryId: string;
  unitOfMeasureId: string;
}
