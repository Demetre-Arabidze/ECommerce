import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { PagedResult } from '../../../shared/models/paged-result';
import {
  ManageProductReviewDto,
  ProductRatingSummaryDto,
  ProductReviewDto,
  ReviewEligibility,
  SaveProductReviewDto,
} from './review.models';

@Injectable({ providedIn: 'root' })
export class ReviewsApi {
  private readonly http = inject(HttpClient);
  private readonly productsUrl = environment.apiBaseUrl + '/products';

  list(productId: number, pageNumber: number): Observable<PagedResult<ProductReviewDto>> {
    return this.http.get<PagedResult<ProductReviewDto>>(this.endpoint(productId), {
      params: { pageNumber, pageSize: 10 },
    });
  }

  summary(productId: number): Observable<ProductRatingSummaryDto> {
    return this.http.get<ProductRatingSummaryDto>(this.endpoint(productId) + '/summary');
  }

  canReview(productId: number): Observable<ReviewEligibility> {
    return this.http.get<ReviewEligibility>(this.endpoint(productId) + '/can-review');
  }

  getMine(productId: number): Observable<ManageProductReviewDto | null> {
    return this.http.get<ManageProductReviewDto | null>(this.endpoint(productId) + '/my');
  }

  create(productId: number, review: SaveProductReviewDto): Observable<ManageProductReviewDto> {
    return this.http.post<ManageProductReviewDto>(this.endpoint(productId), review);
  }

  updateMine(productId: number, review: SaveProductReviewDto): Observable<ManageProductReviewDto> {
    return this.http.put<ManageProductReviewDto>(this.endpoint(productId) + '/my', review);
  }

  deleteMine(productId: number): Observable<void> {
    return this.http.delete<void>(this.endpoint(productId) + '/my');
  }

  private endpoint(productId: number): string {
    return this.productsUrl + '/' + productId + '/reviews';
  }
}
