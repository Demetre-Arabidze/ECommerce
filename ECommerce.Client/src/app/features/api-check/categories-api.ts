import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface CategoryDto {
  readonly id: number;
  readonly name: string;
  readonly description: string | null;
  readonly imageUrl: string | null;
  readonly parentId: number | null;
}

@Injectable({ providedIn: 'root' })
export class CategoriesApi {
  private readonly http = inject(HttpClient);
  readonly endpoint = `${environment.apiBaseUrl}/categories`;

  getAll(): Observable<readonly CategoryDto[]> {
    return this.http.get<readonly CategoryDto[]>(this.endpoint);
  }
}
