import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { environment } from '../../../environments/environment';
import { routes } from '../../app.routes';
import { SESSION_KEY } from '../../core/auth/auth-session';
import { authFixture } from '../../core/auth/auth.fixtures';
import { AuthService } from '../../core/auth/auth.service';
import { jwtInterceptor } from '../../core/auth/jwt.interceptor';
import { productFixture, productPage } from '../catalog/product.fixtures';
import { ProductStatus } from '../catalog/product.models';
import { CategoryDto } from '../categories/categories-api';
import { flushShopping } from '../shopping/shopping.fixtures';
import { availableParents, categoryRows } from './categories/category-hierarchy';

const api = environment.apiBaseUrl;
const products = api + '/products';
const staff = products + '/admin';
const categories = api + '/categories';
const noContent = { status: 204, statusText: 'No Content' };
const root: CategoryDto = {
  id: 1,
  parentId: null,
  name: 'Audio',
  description: null,
  imageUrl: null,
};
const child: CategoryDto = { ...root, id: 2, parentId: 1, name: 'Headphones' };
const grandchild: CategoryDto = { ...root, id: 3, parentId: 2, name: 'Wireless' };
const item = productFixture({
  name: 'Staff fixture headphones',
  brand: 'Studio',
  stock: 7,
  categoryId: root.id,
  categoryName: root.name,
  status: ProductStatus.Inactive,
  pricing: {
    originalPrice: 199.9,
    finalPrice: 149.9,
    discountAmount: 50,
    discountId: 2,
    discountName: 'Offer',
    hasDiscount: true,
  },
});
const picture = {
  id: 5,
  productId: item.id,
  imageUrl: 'https://example.test/main.jpg',
  isPrimary: true,
  displayOrder: 4,
};
const alternative = {
  ...picture,
  id: 6,
  imageUrl: 'https://example.test/alt.jpg',
  isPrimary: false,
  displayOrder: 0,
};
const specification = { id: 8, productId: item.id, name: 'Input', value: 'USB-C' };

describe('Staff product and category management', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.removeItem(SESSION_KEY);
    TestBed.configureTestingModule({
      providers: [
        provideRouter(routes, withComponentInputBinding()),
        provideHttpClient(withInterceptors([jwtInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    try {
      http.verify();
    } finally {
      TestBed.resetTestingModule();
      sessionStorage.removeItem(SESSION_KEY);
    }
  });

  async function settle(harness: RouterTestingHarness) {
    harness.detectChanges();
    await harness.fixture.whenStable();
    harness.detectChanges();
  }

  async function open(path: string, roles: readonly string[] = ['Admin']) {
    if (roles.length) sessionStorage.setItem(SESSION_KEY, JSON.stringify(authFixture(roles)));
    const harness = await RouterTestingHarness.create(path);
    await settle(harness);
    return harness;
  }

  function action(shell: ParentNode, label: string) {
    const button = [...shell.querySelectorAll<HTMLButtonElement>('button')].find(
      (item) => (item.getAttribute('aria-label') ?? item.textContent?.trim()) === label,
    );
    expect(button, label).toBeDefined();
    return button!;
  }

  function set(shell: ParentNode, field: string, value: string) {
    const input = shell.querySelector<HTMLInputElement>('[formControlName="' + field + '"]')!;
    input.value = value;
    input.dispatchEvent(new Event('input', { bubbles: true }));
  }

  function select(shell: ParentNode, field: string, label: string) {
    const select = shell.querySelector<HTMLSelectElement>(
      'select[formControlName="' + field + '"]',
    )!;
    select.value = [...select.options].find(
      (option) => option.textContent?.trim() === label,
    )!.value;
    select.dispatchEvent(new Event('change', { bubbles: true }));
  }

  function submit(shell: ParentNode, selector = 'form') {
    shell
      .querySelector(selector)!
      .dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
  }

  async function edit(roles = ['Admin'], product = item) {
    const harness = await open('/staff/products/17/edit', roles);
    http.expectOne(categories).flush([root]);
    http.expectOne(staff + '/17').flush(product);
    await settle(harness);
    http.expectOne(staff + '/17/images').flush([picture, alternative]);
    http.expectOne(staff + '/17/specifications').flush([specification]);
    await settle(harness);
    return harness;
  }

  it('protects nested edit URLs and keeps their safe sign-in return destination', async () => {
    const harness = await open('/staff/products/17/edit', []);
    http.expectOne(categories).flush([]);
    const router = TestBed.inject(Router);
    expect(router.parseUrl(router.url).queryParamMap.get('returnUrl')).toBe(
      '/staff/products/17/edit',
    );
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Sign in');
    http.expectNone((req) => req.url.startsWith(staff));
  });

  it('keeps the staff product and category screens away from Customer-only sessions', async () => {
    const harness = await open('/staff/products', ['Customer']);
    http.expectOne(categories).flush([]);
    flushShopping(http);
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
    await harness.navigateByUrl('/staff/categories');
    expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('Access denied');
    http.expectNone((req) => req.url.startsWith(staff) || req.url === categories);
  });

  it('uses URL filters, renders inactive products and requests subsequent pages from the server', async () => {
    const harness = await open(
      '/staff/products?search=phone&status=2&categoryId=1&brand=Studio&sortBy=priceasc&inStock=true',
    );
    http.expectOne(categories).flush([root]);
    const first = http.expectOne((req) => req.url === staff);
    expect(first.request.params.get('status')).toBe('2');
    expect(first.request.params.get('categoryId')).toBe('1');
    expect(first.request.params.get('brand')).toBe('Studio');
    expect(first.request.params.get('sortBy')).toBe('priceasc');
    expect(first.request.params.get('inStock')).toBe('true');
    first.flush(productPage([item], 1, 12, 13));
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.product-list')?.textContent).toContain('199.90\u00a0₾');
    expect(shell.querySelector('.product-list')?.textContent).not.toContain('149.90');
    expect(shell.querySelector('.product-list')?.textContent).toContain('Inactive');
    expect(shell.querySelector('.product-list a')?.getAttribute('href')).toBe(
      '/staff/products/17/edit',
    );
    expect(shell.textContent).toContain('13 products');
    shell.querySelector<HTMLAnchorElement>('.pagination a')!.click();
    await settle(harness);
    const next = http.expectOne((req) => req.url === staff && req.params.get('pageNumber') === '2');
    expect(next.request.params.get('search')).toBe('phone');
    next.flush(productPage([productFixture({ id: 18 })], 2, 12, 13));
    await settle(harness);
    expect(shell.textContent).toContain('Page 2 of 2');
    action(shell, 'Clear filters').click();
    await settle(harness);
    const cleared = http.expectOne((req) => req.url === staff);
    expect(cleared.request.params.has('status')).toBe(false);
    expect(cleared.request.params.get('pageNumber')).toBe('1');
    cleared.flush(productPage());
    await settle(harness);
    expect(shell.textContent).toContain('No products match these filters');
  });

  it('cancels stale filtered reads and supports retry when the new request fails', async () => {
    const harness = await open('/staff/products');
    http.expectOne(categories).flush([root]);
    const stale = http.expectOne((req) => req.url === staff);
    const shell = harness.routeNativeElement!;
    set(shell, 'search', 'speaker');
    select(shell, 'status', 'Inactive');
    submit(shell);
    await settle(harness);
    expect(stale.cancelled).toBe(true);
    const filtered = http.expectOne(
      (req) => req.url === staff && req.params.get('search') === 'speaker',
    );
    expect(filtered.request.params.get('status')).toBe('2');
    filtered.flush({ Message: 'Try later.' }, { status: 500, statusText: 'Server Error' });
    await settle(harness);
    expect(shell.textContent).toContain('Try later.');
    action(shell, 'Try again').click();
    await settle(harness);
    http.expectOne((req) => req.url === staff).flush(productPage());
  });

  it('validates creation, leaves initial stock and status to the backend, and opens the editor', async () => {
    const harness = await open('/staff/products/new', ['StoreManager']);
    http.expectOne(categories).flush([root]);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    submit(shell);
    harness.detectChanges();
    expect(shell.textContent).toContain('Enter 2–150 characters');
    expect(shell.querySelector('[formControlName="stock"], [formControlName="status"]')).toBeNull();
    http.expectNone({ method: 'POST', url: products });
    const boundaryName = 'N'.repeat(150);
    const boundaryBrand = 'B'.repeat(100);
    set(shell, 'name', `  ${boundaryName}  `);
    set(shell, 'brand', `  ${boundaryBrand}  `);
    set(shell, 'price', '120.505');
    select(shell, 'categoryId', 'Audio');
    submit(shell);
    harness.detectChanges();
    expect(shell.textContent).toContain('with at most two decimal places');
    http.expectNone({ method: 'POST', url: products });
    set(shell, 'price', '120.50');
    submit(shell);
    submit(shell);
    const request = http.expectOne({ method: 'POST', url: products });
    expect(request.request.body).toEqual({
      name: boundaryName,
      price: 120.5,
      brand: boundaryBrand,
      description: '',
      categoryId: 1,
      minimumStock: 0,
    });
    request.flush(
      { ...item, stock: 0, status: ProductStatus.Active },
      { status: 201, statusText: 'Created' },
    );
    await settle(harness);
    expect(TestBed.inject(Router).url).toBe('/staff/products/17/edit');
    http.expectOne(categories).flush([root]);
    http.expectOne(staff + '/17').flush(item);
    await settle(harness);
    http.expectOne(staff + '/17/images').flush([]);
    http.expectOne(staff + '/17/specifications').flush([]);
  });

  it('blocks another creation after a network failure with an uncertain outcome', async () => {
    const harness = await open('/staff/products/new');
    http.expectOne(categories).flush([root]);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    set(shell, 'name', 'New speaker');
    set(shell, 'price', '25');
    select(shell, 'categoryId', 'Audio');
    submit(shell);
    http.expectOne({ method: 'POST', url: products }).error(new ProgressEvent('error'));
    await settle(harness);
    expect(shell.querySelector('app-staff-feedback [role="alert"]')?.textContent).toContain(
      'could not be confirmed',
    );
    submit(shell);
    http.expectNone({ method: 'POST', url: products });
  });

  it('lets StoreManager reactivate, sends original pricing and confirms deactivation', async () => {
    const harness = await edit(['StoreManager']);
    const shell = harness.routeNativeElement!;
    expect(shell.querySelector('.product-facts')?.textContent).toContain('7');
    expect(shell.querySelector('a[href="/staff/inventory/17"]')?.textContent).toContain(
      'Manage inventory',
    );
    expect(shell.querySelector('a[href="/staff/reviews/17"]')?.textContent).toContain(
      'Manage reviews',
    );
    expect(shell.querySelector<HTMLInputElement>('[formControlName="price"]')?.value).toBe('199.9');
    expect(shell.textContent).not.toContain('Soft-delete product');
    select(shell, 'status', 'Active');
    submit(shell);
    const update = http.expectOne({ method: 'PUT', url: products + '/17' });
    expect(update.request.body).toMatchObject({ price: 199.9, status: ProductStatus.Active });
    expect(update.request.body).not.toHaveProperty('images');
    expect(update.request.body).not.toHaveProperty('stock');
    update.flush({ ...item, status: ProductStatus.Active });
    await settle(harness);
    select(shell, 'status', 'Inactive');
    submit(shell);
    harness.detectChanges();
    http.expectNone({ method: 'PUT', url: products + '/17' });
    action(shell, 'Confirm deactivation').click();
    const deactivate = http.expectOne({ method: 'PUT', url: products + '/17' });
    expect(deactivate.request.body.status).toBe(ProductStatus.Inactive);
    deactivate.flush(item);
    await settle(harness);
    expect(shell.querySelector('.panel .badge')?.textContent?.trim()).toBe('Inactive');
  });

  it('offers Admin-only soft deletion and reloads the retained product after confirmation', async () => {
    const harness = await edit(['Admin'], { ...item, status: ProductStatus.Active });
    const shell = harness.routeNativeElement!;
    action(shell, 'Soft-delete product').click();
    harness.detectChanges();
    action(shell, 'Cancel').click();
    http.expectNone({ method: 'DELETE', url: products + '/17' });
    harness.detectChanges();
    action(shell, 'Soft-delete product').click();
    harness.detectChanges();
    action(shell, 'Confirm soft deletion').click();
    http.expectOne({ method: 'DELETE', url: products + '/17' }).flush(null, noContent);
    await settle(harness);
    http.expectOne(staff + '/17').flush(item);
    await settle(harness);
    http.expectOne(staff + '/17/images').flush([]);
    http.expectOne(staff + '/17/specifications').flush([]);
    expect(shell.querySelector('.panel .badge')?.textContent?.trim()).toBe('Inactive');
  });

  it('manages URL images and reloads the authoritative primary and replacement images', async () => {
    const harness = await edit(['StoreManager']);
    const shell = harness.routeNativeElement!.querySelector('app-staff-product-images')!;
    expect(shell.querySelector('.entry .badge')?.textContent).toContain('Primary');
    set(shell, 'imageUrl', 'javascript:alert(1)');
    submit(shell);
    await settle(harness);
    expect(shell.textContent).toContain('HTTP or HTTPS');
    http.expectNone({ method: 'POST', url: products + '/17/images' });
    const urlPrefix = 'https://example.test/';
    const boundaryUrl = urlPrefix + 'x'.repeat(500 - urlPrefix.length);
    set(shell, 'imageUrl', boundaryUrl + 'x');
    submit(shell);
    http.expectNone({ method: 'POST', url: products + '/17/images' });
    set(shell, 'imageUrl', `  ${boundaryUrl}  `);
    set(shell, 'displayOrder', '3');
    action(shell, 'Preview image').click();
    harness.detectChanges();
    expect(shell.querySelector('.preview img')?.getAttribute('src')).toBe(boundaryUrl);
    submit(shell);
    const add = http.expectOne({ method: 'POST', url: products + '/17/images' });
    expect(add.request.body).toEqual({ imageUrl: boundaryUrl, displayOrder: 3 });
    const created = {
      ...alternative,
      id: 7,
      imageUrl: boundaryUrl,
      displayOrder: 3,
    };
    add.flush(created, { status: 201, statusText: 'Created' });
    await settle(harness);
    http.expectOne(staff + '/17/images').flush([picture, alternative, created]);
    await settle(harness);
    action(shell, 'Set image 6 as primary').click();
    http
      .expectOne({ method: 'PUT', url: products + '/17/images/6/primary' })
      .flush(null, noContent);
    await settle(harness);
    http
      .expectOne(staff + '/17/images')
      .flush([{ ...alternative, isPrimary: true }, created, { ...picture, isPrimary: false }]);
    await settle(harness);
    expect(shell.querySelector('.entry img')?.getAttribute('src')).toBe(alternative.imageUrl);
    action(shell, 'Remove image 6').click();
    harness.detectChanges();
    action(shell, 'Confirm image removal').click();
    http.expectOne({ method: 'DELETE', url: products + '/17/images/6' }).flush(null, noContent);
    await settle(harness);
    http.expectOne(staff + '/17/images').flush([{ ...created, isPrimary: true }, picture]);
    await settle(harness);
    expect(shell.querySelector('.entry img')?.getAttribute('src')).toBe(created.imageUrl);
  });

  it('adds, edits and deletes specifications and displays duplicate conflicts', async () => {
    const harness = await edit(['StoreManager']);
    const shell = harness.routeNativeElement!.querySelector('app-staff-product-specifications')!;
    const extra = { ...specification, id: 9, name: 'Color', value: 'Blue' };
    set(shell, 'name', 'Color');
    set(shell, 'value', 'Blue');
    submit(shell);
    http
      .expectOne({ method: 'POST', url: products + '/17/specifications' })
      .flush(extra, { status: 201, statusText: 'Created' });
    await settle(harness);
    http.expectOne(staff + '/17/specifications').flush([extra, specification]);
    await settle(harness);
    action(shell, 'Edit specification Color').click();
    set(shell, 'name', 'Input');
    submit(shell);
    http
      .expectOne({ method: 'PUT', url: products + '/17/specifications/9' })
      .flush(
        { Message: 'A specification with this name already exists.' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle(harness);
    expect(shell.querySelector('[role=alert]')?.textContent).toContain('already exists');
    set(shell, 'name', 'Finish');
    submit(shell);
    http
      .expectOne({ method: 'PUT', url: products + '/17/specifications/9' })
      .flush({ ...extra, name: 'Finish' });
    await settle(harness);
    http
      .expectOne(staff + '/17/specifications')
      .flush([{ ...extra, name: 'Finish' }, specification]);
    await settle(harness);
    action(shell, 'Remove specification Finish').click();
    harness.detectChanges();
    action(shell, 'Confirm specification removal').click();
    http
      .expectOne({ method: 'DELETE', url: products + '/17/specifications/9' })
      .flush(null, noContent);
    await settle(harness);
    http.expectOne(staff + '/17/specifications').flush([specification]);
  });

  it('renders the hierarchy, creates root and child categories, and excludes self and descendants on edit', async () => {
    const harness = await open('/staff/categories', ['StoreManager']);
    http.expectOne(categories).flush([grandchild, child, root]);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    expect(
      [...shell.querySelectorAll('.categories h2')].map((heading) => heading.textContent),
    ).toEqual(['Audio', 'Headphones', 'Wireless']);
    expect(shell.querySelector('button[aria-label="Delete category Audio"]')).toBeNull();
    action(shell, 'New category').click();
    harness.detectChanges();
    set(shell, 'name', 'Home');
    submit(shell);
    const create = http.expectOne({ method: 'POST', url: categories });
    expect(create.request.body.parentId).toBeNull();
    const newRoot = { ...root, id: 4, name: 'Home' };
    create.flush(newRoot, { status: 201, statusText: 'Created' });
    await settle(harness);
    http.expectOne(categories).flush([grandchild, child, root, newRoot]);
    await settle(harness);
    action(shell, 'Add subcategory to Home').click();
    await settle(harness);
    set(shell, 'name', 'Speakers');
    submit(shell);
    const sub = http.expectOne({ method: 'POST', url: categories });
    expect(sub.request.body.parentId).toBe(4);
    const newChild = { ...root, id: 5, name: 'Speakers', parentId: 4 };
    sub.flush(newChild, { status: 201, statusText: 'Created' });
    await settle(harness);
    http.expectOne(categories).flush([grandchild, child, root, newRoot, newChild]);
    await settle(harness);
    action(shell, 'Edit category Headphones').click();
    await settle(harness);
    http.expectOne(categories + '/2').flush(child);
    await settle(harness);
    const options = [...shell.querySelectorAll('[formControlName="parentId"] option')].map(
      (option) => option.textContent,
    );
    expect(options.join(' ')).not.toMatch(/Headphones|Wireless/);
    select(shell, 'parentId', 'Home (#4)');
    submit(shell);
    const save = http.expectOne({ method: 'PUT', url: categories + '/2' });
    expect(save.request.body.parentId).toBe(4);
    save.flush({ ...child, parentId: 4 });
    await settle(harness);
    http
      .expectOne(categories)
      .flush([grandchild, { ...child, parentId: 4 }, root, newRoot, newChild]);
  });

  it('shows Admin category deletion conflicts and refreshes storefront categories after successful deletion', async () => {
    const harness = await open('/staff/categories');
    http.expectOne(categories).flush([root, child]);
    await settle(harness);
    const shell = harness.routeNativeElement!;
    action(shell, 'Delete category Audio').click();
    harness.detectChanges();
    http.expectNone({ method: 'DELETE', url: categories + '/1' });
    action(shell, 'Confirm category deletion').click();
    http
      .expectOne({ method: 'DELETE', url: categories + '/1' })
      .flush(
        { Message: 'Cannot delete a category that has subcategories.' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle(harness);
    expect(shell.querySelector('[role=alert]')?.textContent).toContain('has subcategories');
    action(shell, 'Delete category Headphones').click();
    harness.detectChanges();
    action(shell, 'Confirm category deletion').click();
    http.expectOne({ method: 'DELETE', url: categories + '/2' }).flush(null, noContent);
    await settle(harness);
    http.expectOne(categories).flush([root]);
    await harness.navigateByUrl('/');
    http.expectOne(categories).flush([root]);
    http.expectOne((request) => request.url === products).flush(productPage());
    await settle(harness);
    expect(harness.routeNativeElement?.querySelector('#store-navigation')?.textContent).toContain(
      'Audio',
    );
    expect(
      harness.routeNativeElement?.querySelector('#store-navigation')?.textContent,
    ).not.toContain('Headphones');
  });

  it('safely handles orphan, self-referential and cyclic categories', () => {
    const malformed = [
      root,
      { ...child, parentId: 700 },
      { ...grandchild, parentId: 3 },
      { ...child, id: 4, parentId: 5 },
      { ...child, id: 5, parentId: 4 },
    ];
    const rows = categoryRows(malformed);
    expect(new Set(rows.map((row) => row.category.id)).size).toBe(5);
    expect(rows.filter((row) => row.detached)).toHaveLength(4);
    expect(availableParents(malformed, null)).toEqual([root]);
  });

  it('clears and cancels a pending staff edit when the account changes', async () => {
    const harness = await open('/staff/products/17/edit');
    http.expectOne(categories).flush([root]);
    const stale = http.expectOne(staff + '/17');
    TestBed.inject(AuthService)
      .login({ email: 'other@example.test', password: 'FixturePassword1' })
      .subscribe();
    http.expectOne(api + '/auth/login').flush({ ...authFixture(['StoreManager']), userId: 72 });
    await settle(harness);
    expect(stale.cancelled).toBe(true);
    http.expectOne(categories).flush([root]);
    http.expectOne(staff + '/17').flush(null, { status: 404, statusText: 'Not Found' });
    await settle(harness);
    expect(harness.routeNativeElement?.textContent).toContain('Product not found');
    expect(harness.routeNativeElement?.querySelector('[formControlName="name"]')).toBeNull();
  });
});
