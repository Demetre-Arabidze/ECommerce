using ECommerce.Application.DTOs.Adresses;

namespace ECommerce.Application.Contracts.Services
{
    public interface IAddressService
    {
        Task<IEnumerable<AddressDto>> GetAllAsync(int userId);

        Task<AddressDto> GetByIdAsync(int userId,int addressId);

        Task<AddressDto> CreateAsync(int userId,CreateAddressDto request);

        Task<AddressDto> UpdateAsync(int userId,int addressId,UpdateAddressDto request);

        Task DeleteAsync(int userId,int addressId);

        Task SetDefaultAsync(int userId,int addressId);
    }
}
