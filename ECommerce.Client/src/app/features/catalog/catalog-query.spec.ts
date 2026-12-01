import { convertToParamMap } from '@angular/router';
import { DEFAULT_CATALOG_QUERY, catalogParams, readCatalogQuery } from './catalog-query';
import { productSorts } from './product.models';

describe('catalog query parameters', () => {
  it.each(productSorts)('preserves the supported %s sort', (sortBy) => {
    expect(readCatalogQuery(convertToParamMap({ sortBy })).sortBy).toBe(sortBy);
  });

  it('round-trips every filter, including zero prices and out-of-stock selection', () => {
    const params = {
      search: 'phones',
      categoryId: 3,
      brand: 'Demo',
      minPrice: 0,
      maxPrice: 699.5,
      inStock: false,
      sortBy: 'priceasc',
      pageNumber: 3,
      pageSize: 24,
    };
    const serialized = Object.fromEntries(
      Object.entries(params).map(([key, value]) => [key, String(value)]),
    );
    expect(catalogParams(readCatalogQuery(convertToParamMap(serialized)))).toEqual(params);
  });

  it('falls back to valid defaults and drops malformed direct-link filters', () => {
    const query = readCatalogQuery(
      convertToParamMap({
        search: 'a'.repeat(201),
        brand: 'b'.repeat(101),
        categoryId: '3.5',
        minPrice: '0x10',
        maxPrice: 'Infinity',
        inStock: 'yes',
        pageNumber: '2147483648',
        pageSize: 101,
        sortBy: 'unsupported',
      }),
    );
    expect(catalogParams(query)).toEqual({});
    expect(query.pageSize).toBe(DEFAULT_CATALOG_QUERY.pageSize);
    expect(query.pageNumber).toBe(1);
  });

  it('drops inverted price intervals from URLs', () => {
    expect(
      catalogParams(readCatalogQuery(convertToParamMap({ minPrice: '200', maxPrice: '100' }))),
    ).toEqual({});
  });
});
