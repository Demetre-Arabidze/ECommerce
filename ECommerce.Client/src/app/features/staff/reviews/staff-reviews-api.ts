import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../../environments/environment';
import { PagedResult } from '../../../shared/models/paged-result';
import { ManageProductReviewDto } from '../../catalog/reviews/review.models';

export interface StaffReviewQuery {
  readonly productId: number;
  readonly isHidden: boolean | null;
  readonly pageNumber: number;
  readonly pageSize: number;
}

export interface UpdateReviewVisibilityDto {
  readonly isHidden: boolean;
}

@Injectable({ providedIn: 'root' })
export class StaffReviewsApi {
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/reviews';

  list({ productId, isHidden, pageNumber, pageSize }: StaffReviewQuery) {
    return this.http.get<PagedResult<ManageProductReviewDto>>(this.url + '/admin/' + productId, {
      params: {
        pageNumber,
        pageSize,
        ...(isHidden !== null ? { isHidden } : {}),
      },
    });
  }

  updateVisibility(reviewId: number, request: UpdateReviewVisibilityDto) {
    return this.http.put<ManageProductReviewDto>(
      this.url + '/' + reviewId + '/visibility',
      request,
    );
  }

  delete(reviewId: number) {
    return this.http.delete<void>(this.url + '/' + reviewId);
  }
}
