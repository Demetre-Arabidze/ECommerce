export interface UpdateAddressDto {
  readonly recipientName: string;
  readonly phoneNumber: string;
  readonly addressLine: string;
  readonly city: string;
  readonly postalCode: string;
  readonly country: string;
}

export interface CreateAddressDto extends UpdateAddressDto {
  readonly isDefault: boolean;
}

export interface AddressDto extends CreateAddressDto {
  readonly id: number;
  readonly createdAt: string;
}
