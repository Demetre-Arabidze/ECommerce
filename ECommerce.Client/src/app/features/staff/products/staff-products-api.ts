import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { ParamMap } from '@angular/router';
import { environment } from '../../../../environments/environment';
import { PagedResult } from '../../../shared/models/paged-result';
import { catalogParams, readCatalogQuery, sameCatalogQuery } from '../../catalog/catalog-query';
import {
  ProductDto,
  ProductImageDto,
  ProductQuery,
  ProductSpecificationDto,
  ProductStatus,
} from '../../catalog/product.models';

export interface StaffProductQuery extends ProductQuery {
  readonly status?: ProductStatus;
}

export function readStaffProductQuery(params: ParamMap): StaffProductQuery {
  const value = params.get('status');
  const status =
    value === '1' ? ProductStatus.Active : value === '2' ? ProductStatus.Inactive : undefined;
  return { ...readCatalogQuery(params), status };
}

export function sameStaffProductQuery(
  first: StaffProductQuery,
  second: StaffProductQuery,
): boolean {
  return first.status === second.status && sameCatalogQuery(first, second);
}

export interface CreateProductDto {
  readonly name: string;
  readonly description: string | null;
  readonly brand: string | null;
  readonly price: number;
  readonly categoryId: number;
  readonly minimumStock: number;
}

export interface UpdateProductDto extends CreateProductDto {
  readonly status: ProductStatus;
}

export type AddProductImageDto = Pick<ProductImageDto, 'imageUrl' | 'displayOrder'>;
export type SaveProductSpecificationDto = Pick<ProductSpecificationDto, 'name' | 'value'>;

@Injectable({ providedIn: 'root' })
export class StaffProductsApi {
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/products';
  private readonly admin = this.url + '/admin';

  list(query: StaffProductQuery) {
    return this.http.get<PagedResult<ProductDto>>(this.admin, {
      params: {
        ...catalogParams(query),
        sortBy: query.sortBy,
        pageNumber: query.pageNumber,
        pageSize: query.pageSize,
        ...(query.status === undefined ? {} : { status: query.status }),
      },
    });
  }

  get(id: number) {
    return this.http.get<ProductDto>(this.admin + '/' + id);
  }

  create(request: CreateProductDto) {
    return this.http.post<ProductDto>(this.url, request);
  }

  update(id: number, request: UpdateProductDto) {
    return this.http.put<ProductDto>(this.url + '/' + id, request);
  }

  softDelete(id: number) {
    return this.http.delete<void>(this.url + '/' + id);
  }

  images(id: number) {
    return this.http.get<readonly ProductImageDto[]>(this.admin + '/' + id + '/images');
  }

  addImage(id: number, request: AddProductImageDto) {
    return this.http.post<ProductImageDto>(this.url + '/' + id + '/images', request);
  }

  setPrimary(id: number, imageId: number) {
    return this.http.put<void>(this.url + '/' + id + '/images/' + imageId + '/primary', null);
  }

  removeImage(id: number, imageId: number) {
    return this.http.delete<void>(this.url + '/' + id + '/images/' + imageId);
  }

  specifications(id: number) {
    return this.http.get<readonly ProductSpecificationDto[]>(
      this.admin + '/' + id + '/specifications',
    );
  }

  addSpecification(id: number, request: SaveProductSpecificationDto) {
    return this.http.post<ProductSpecificationDto>(
      this.url + '/' + id + '/specifications',
      request,
    );
  }

  updateSpecification(id: number, specId: number, request: SaveProductSpecificationDto) {
    return this.http.put<ProductSpecificationDto>(
      this.url + '/' + id + '/specifications/' + specId,
      request,
    );
  }

  removeSpecification(id: number, specId: number) {
    return this.http.delete<void>(this.url + '/' + id + '/specifications/' + specId);
  }
}
