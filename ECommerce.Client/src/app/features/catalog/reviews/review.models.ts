export interface ProductReviewDto {
  readonly id: number;
  readonly productId: number;
  readonly rating: number;
  readonly title: string | null;
  readonly comment: string;
  readonly isVerifiedPurchase: boolean;
  readonly createdAt: string;
  readonly updatedAt: string | null;
}

export interface ManageProductReviewDto extends ProductReviewDto {
  readonly userId: number;
  readonly isHidden: boolean;
}

export interface ProductRatingSummaryDto {
  readonly averageRating: number;
  readonly totalReviews: number;
  readonly fiveStarCount: number;
  readonly fourStarCount: number;
  readonly threeStarCount: number;
  readonly twoStarCount: number;
  readonly oneStarCount: number;
}

export interface SaveProductReviewDto {
  readonly rating: number;
  readonly title: string | null;
  readonly comment: string;
}

export interface ReviewEligibility {
  readonly canReview: boolean;
}
