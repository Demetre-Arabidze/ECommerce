import { ParamMap } from '@angular/router';
import { ProductQuery, ProductSort, productSorts } from './product.models';

export const DEFAULT_CATALOG_QUERY: ProductQuery = {
  sortBy: 'newest',
  pageNumber: 1,
  pageSize: 12,
};

const maxInteger = 2_147_483_647;
const decimalLimit = 7.922816251426434e28;

export function readCatalogQuery(params: ParamMap): ProductQuery {
  const minPrice = parsePrice(params.get('minPrice'));
  const maxPrice = parsePrice(params.get('maxPrice'));
  const pricesInOrder = minPrice === undefined || maxPrice === undefined || minPrice <= maxPrice;
  const availability = params.get('inStock')?.toLowerCase();
  const sort = params.get('sortBy')?.trim().toLowerCase();

  return {
    search: readText(params.get('search'), 200),
    brand: readText(params.get('brand'), 100),
    categoryId: positiveInt(params.get('categoryId')),
    minPrice: pricesInOrder ? minPrice : undefined,
    maxPrice: pricesInOrder ? maxPrice : undefined,
    inStock: availability === 'true' ? true : availability === 'false' ? false : undefined,
    sortBy: productSorts.find((item): item is ProductSort => item === sort) ?? 'newest',
    pageNumber: positiveInt(params.get('pageNumber')) ?? DEFAULT_CATALOG_QUERY.pageNumber,
    pageSize: positiveInt(params.get('pageSize'), 100) ?? DEFAULT_CATALOG_QUERY.pageSize,
  };
}

export function catalogParams(query: ProductQuery): Record<string, string | number | boolean> {
  const params: Record<string, string | number | boolean> = {};
  if (query.search) params['search'] = query.search;
  if (query.categoryId !== undefined) params['categoryId'] = query.categoryId;
  if (query.brand) params['brand'] = query.brand;
  if (query.minPrice !== undefined) params['minPrice'] = query.minPrice;
  if (query.maxPrice !== undefined) params['maxPrice'] = query.maxPrice;
  if (query.inStock !== undefined) params['inStock'] = query.inStock;
  if (query.sortBy !== DEFAULT_CATALOG_QUERY.sortBy) params['sortBy'] = query.sortBy;
  if (query.pageNumber !== DEFAULT_CATALOG_QUERY.pageNumber)
    params['pageNumber'] = query.pageNumber;
  if (query.pageSize !== DEFAULT_CATALOG_QUERY.pageSize) params['pageSize'] = query.pageSize;
  return params;
}

export function sameCatalogQuery(first: ProductQuery, second: ProductQuery): boolean {
  return (
    first.search === second.search &&
    first.categoryId === second.categoryId &&
    first.brand === second.brand &&
    first.minPrice === second.minPrice &&
    first.maxPrice === second.maxPrice &&
    first.inStock === second.inStock &&
    first.sortBy === second.sortBy &&
    first.pageNumber === second.pageNumber &&
    first.pageSize === second.pageSize
  );
}

export function positiveInt(raw: string | null, max = maxInteger): number | undefined {
  if (raw === null || !/^\d+$/.test(raw)) return undefined;
  const value = Number(raw);
  return Number.isInteger(value) && value >= 1 && value <= max ? value : undefined;
}

export function isCatalogPrice(value: number): boolean {
  return Number.isFinite(value) && value >= 0 && value < decimalLimit;
}

function parsePrice(raw: string | null): number | undefined {
  if (raw === null || !/^(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d+)?$/i.test(raw.trim()))
    return undefined;
  const value = Number(raw);
  return isCatalogPrice(value) ? value : undefined;
}

function readText(raw: string | null, limit: number): string | undefined {
  const value = raw?.trim();
  return value && value.length <= limit ? value : undefined;
}
