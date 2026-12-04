import { Component, input } from '@angular/core';
import { UpdateAddressDto } from './address.models';

@Component({
  selector: 'app-address-text',
  template: `
    @let value = address();
    <address>
      <strong>{{ value.recipientName }}</strong>
      <span>{{ value.addressLine }}</span>
      <span>{{ value.city }} {{ value.postalCode }}, {{ value.country }}</span>
      <span>{{ value.phoneNumber }}</span>
    </address>
  `,
  styles: `
    address {
      display: grid;
      gap: var(--space-1);
      color: var(--color-muted);
      font-style: normal;
      overflow-wrap: anywhere;
    }

    strong {
      color: var(--color-text);
    }
  `,
})
export class AddressText {
  readonly address = input.required<UpdateAddressDto>();
}
