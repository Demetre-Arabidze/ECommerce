export const cartQuantityLimits = {
  unitsPerProduct: 100,
  totalUnits: 1_000,
  distinctProducts: 100,
} as const;

export function validCartQuantity(quantity: number, maximum: number = cartQuantityLimits.unitsPerProduct): boolean {
  return Number.isInteger(quantity) && quantity > 0 && quantity <= maximum;
}
