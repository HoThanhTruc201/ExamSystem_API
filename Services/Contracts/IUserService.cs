using JWT.DTOs.Users;

namespace JWT.Services.Contracts
{
    public interface IUserService
    {
        Task<List<UserResponse>> GetAllAsync();
        Task<UserResponse> GetByIdAsync(int id);
        Task<UserResponse> UpdateAsync(int id, UpdateUserRequest request);
        Task<string> SoftDeleteAsync(int id);
    }
}
