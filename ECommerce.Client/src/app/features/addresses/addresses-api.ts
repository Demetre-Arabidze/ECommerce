import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../../environments/environment';
import { AddressDto, CreateAddressDto, UpdateAddressDto } from './address.models';

@Injectable({ providedIn: 'root' })
export class AddressesApi {
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/addresses';

  list() {
    return this.http.get<readonly AddressDto[]>(this.url);
  }

  get(id: number) {
    return this.http.get<AddressDto>(this.url + '/' + id);
  }

  create(request: CreateAddressDto) {
    return this.http.post<AddressDto>(this.url, request);
  }

  update(id: number, request: UpdateAddressDto) {
    return this.http.put<AddressDto>(this.url + '/' + id, request);
  }

  setDefault(id: number) {
    return this.http.put<void>(this.url + '/' + id + '/default', null);
  }

  remove(id: number) {
    return this.http.delete<void>(this.url + '/' + id);
  }
}
