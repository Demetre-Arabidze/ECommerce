import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { productFixture } from '../product.fixtures';
import { ProductCard } from './product-card';

describe('ProductCard', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [ProductCard],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
  });

  it('shows the authoritative GEL price, an image fallback and no invented rating', () => {
    const fixture = TestBed.createComponent(ProductCard);
    fixture.componentRef.setInput('product', productFixture());
    fixture.detectChanges();
    const card = fixture.nativeElement as HTMLElement;

    expect(card.textContent).toContain('199.90\u00a0₾');
    expect(card.textContent).toContain('Image unavailable');
    expect(card.textContent).toContain('No reviews yet');
    expect(card.textContent).toContain('Out of stock');
    expect(card.querySelector('s')).toBeNull();
    expect(card.querySelector('.offer')).toBeNull();
    expect(card.querySelector('a')?.getAttribute('href')).toBe('/products/17');
  });

  it('shows a discounted final price alongside the original, real ratings and availability', () => {
    const fixture = TestBed.createComponent(ProductCard);
    fixture.componentRef.setInput(
      'product',
      productFixture({
        stock: 8,
        averageRating: 4.5,
        reviewCount: 2,
        pricing: {
          originalPrice: 199.9,
          finalPrice: 149.9,
          discountAmount: 50,
          discountId: 2,
          discountName: 'Test offer',
          hasDiscount: true,
        },
      }),
    );
    fixture.detectChanges();
    const card = fixture.nativeElement as HTMLElement;

    expect(card.querySelector('app-product-price strong')?.textContent).toContain('149.90\u00a0₾');
    expect(card.querySelector('app-product-price s')?.textContent).toContain('199.90\u00a0₾');
    expect(card.querySelector('.offer')?.textContent).toContain('Offer');
    expect(card.querySelector('.rating')?.textContent).toContain('4.5');
    expect(card.querySelector('.rating')?.textContent).toContain('2 reviews');
    expect(card.querySelector('.availability')?.textContent).toContain('In stock');
  });

  it('falls back when a primary image cannot load', () => {
    const fixture = TestBed.createComponent(ProductCard);
    fixture.componentRef.setInput(
      'product',
      productFixture({ primaryImageUrl: 'https://example.test/product.jpg' }),
    );
    fixture.detectChanges();
    const card = fixture.nativeElement as HTMLElement;
    const image = card.querySelector('img')!;

    expect(image.src).toBe('https://example.test/product.jpg');
    image.dispatchEvent(new Event('error'));
    fixture.detectChanges();
    expect(card.querySelector('img')).toBeNull();
    expect(card.textContent).toContain('Image unavailable');
  });
});
