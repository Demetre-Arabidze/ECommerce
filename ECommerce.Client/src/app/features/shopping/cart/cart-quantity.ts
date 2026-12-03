export function validCartQuantity(quantity: number, maximum = 2_147_483_647): boolean {
  return (
    Number.isInteger(quantity) && quantity > 0 && quantity <= maximum && quantity <= 2_147_483_647
  );
}
