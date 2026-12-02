import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PagedResult } from '../../shared/models/paged-result';
import { catalogParams } from './catalog-query';
import {
  ProductDto,
  ProductImageDto,
  ProductQuery,
  ProductSpecificationDto,
} from './product.models';

@Injectable({ providedIn: 'root' })
export class ProductsApi {
  private readonly http = inject(HttpClient);
  private readonly endpoint = environment.apiBaseUrl + '/products';

  list(query: ProductQuery): Observable<PagedResult<ProductDto>> {
    const params = new HttpParams({
      fromObject: {
        ...catalogParams(query),
        sortBy: query.sortBy,
        pageNumber: query.pageNumber,
        pageSize: query.pageSize,
      },
    });
    return this.http.get<PagedResult<ProductDto>>(this.endpoint, { params });
  }

  getImages(id: number): Observable<readonly ProductImageDto[]> {
    return this.http.get<readonly ProductImageDto[]>(this.endpoint + '/' + id + '/images');
  }

  getSpecifications(id: number): Observable<readonly ProductSpecificationDto[]> {
    return this.http.get<readonly ProductSpecificationDto[]>(
      this.endpoint + '/' + id + '/specifications',
    );
  }

  getById(id: number): Observable<ProductDto> {
    return this.http.get<ProductDto>(this.endpoint + '/' + id);
  }
}
