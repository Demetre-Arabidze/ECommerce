using ECommerce.Application.Contracts.Repositories;
using ECommerce.Application.Contracts.Services;
using ECommerce.Application.DTOs.Adresses;
using ECommerce.Application.Exceptions;
using ECommerce.Domain.Entities;
using MapsterMapper;
using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.Services
{
    public class AddressService : IAddressService
    {
        private readonly IAddressRepository _addressRepository;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IMapper _mapper;

        public AddressService(
            IAddressRepository addressRepository,
            IUnitOfWork unitOfWork,
            IMapper mapper)
        {
            _addressRepository = addressRepository;
            _unitOfWork = unitOfWork;
            _mapper = mapper;
        }

        public async Task<IEnumerable<AddressDto>> GetAllAsync(int userId)
        {
            var addresses = await _addressRepository
                .GetByUserIdAsync(userId);

            return _mapper.Map<List<AddressDto>>(addresses);
        }

        public async Task<AddressDto> GetByIdAsync(int userId,int addressId)
        {
            var address = await GetExistingAddressAsync(
                userId, addressId);

            return _mapper.Map<AddressDto>(address);
        }

        public async Task<AddressDto> CreateAsync(int userId,CreateAddressDto request)
        {
            ValidateAddress(request);

            var address = new Address
            {
                UserId = userId,
                RecipientName = request.RecipientName.Trim(),
                PhoneNumber = request.PhoneNumber.Trim(),
                AddressLine = request.AddressLine.Trim(),
                City = request.City.Trim(),
                PostalCode = request.PostalCode.Trim(),
                Country = request.Country.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            await _unitOfWork.ExecuteAddressMutationAsync(userId, async () =>
            {
                var addresses = await _addressRepository
                    .GetByUserIdAsync(userId);

                bool shouldBeDefault =
                    request.IsDefault ||
                    !addresses.Any(a => a.IsDefault);

                if (shouldBeDefault)
                {
                    foreach (var existing in addresses
                        .Where(a => a.IsDefault))
                    {
                        existing.IsDefault = false;
                    }

                    await _unitOfWork.SaveChangesAsync();
                }

                address.IsDefault = shouldBeDefault;

                await _addressRepository.AddAsync(address);

                await _unitOfWork.SaveChangesAsync();
            });

            return _mapper.Map<AddressDto>(address);
        }

        public async Task<AddressDto> UpdateAsync(int userId,int addressId,UpdateAddressDto request)
        {
            ValidateAddress(request);
            AddressDto? updated = null;

            await _unitOfWork.ExecuteAddressMutationAsync(userId, async () =>
            {
                var address = await GetExistingAddressAsync(userId, addressId);
                address.RecipientName = request.RecipientName.Trim();
                address.PhoneNumber = request.PhoneNumber.Trim();
                address.AddressLine = request.AddressLine.Trim();
                address.City = request.City.Trim();
                address.PostalCode = request.PostalCode.Trim();
                address.Country = request.Country.Trim();

                await _unitOfWork.SaveChangesAsync();
                updated = _mapper.Map<AddressDto>(address);
            });

            return updated!;
        }


        public async Task SetDefaultAsync(int userId,int addressId)
        {
            await _unitOfWork.ExecuteAddressMutationAsync(userId, async () =>
            {
                var addresses = await _addressRepository
                    .GetByUserIdAsync(userId);

                var target = addresses
                    .FirstOrDefault(a => a.Id == addressId);

                if (target == null)
                {
                    throw new NotFoundException(
                        "Address not found.");
                }

                if (target.IsDefault)
                {
                    return;
                }

                foreach (var address in addresses
                    .Where(a => a.IsDefault))
                {
                    address.IsDefault = false;
                }

                // Remove the previous default first.
                await _unitOfWork.SaveChangesAsync();

                target.IsDefault = true;

                // Assign the new default.
                await _unitOfWork.SaveChangesAsync();
            });
        }


        public async Task DeleteAsync(int userId,int addressId)
        {
            await _unitOfWork.ExecuteAddressMutationAsync(userId, async () =>
            {
                var addresses = await _addressRepository
                    .GetByUserIdAsync(userId);

                var address = addresses
                    .FirstOrDefault(a => a.Id == addressId);

                if (address == null)
                {
                    throw new NotFoundException(
                        "Address not found.");
                }

                bool wasDefault = address.IsDefault;

                _addressRepository.Delete(address);

                await _unitOfWork.SaveChangesAsync();

                if (wasDefault)
                {
                    var replacement = addresses
                        .Where(a => a.Id != addressId)
                        .OrderByDescending(a => a.CreatedAt)
                        .ThenByDescending(a => a.Id)
                        .FirstOrDefault();

                    if (replacement != null)
                    {
                        replacement.IsDefault = true;

                        await _unitOfWork.SaveChangesAsync();
                    }
                }
            });
        }

        private async Task<Address> GetExistingAddressAsync(int userId,int addressId)
        {
            var address = await _addressRepository
                .GetByUserAndIdAsync(userId, addressId);

            if (address == null)
            {
                throw new NotFoundException(
                    "Address not found.");
            }

            return address;
        }

        private static void ValidateAddress(object request)
        {
            var context = new ValidationContext(request);

            var results = new List<ValidationResult>();

            bool isValid = Validator.TryValidateObject(
                request,
                context,
                results,
                validateAllProperties: true);

            if (!isValid)
            {
                var message = string.Join(
                    " ",
                    results.Select(r => r.ErrorMessage));

                throw new BadRequestException(message);
            }
        }
    }
}
