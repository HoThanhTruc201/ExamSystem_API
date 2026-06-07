using JWT.DTOs.Users;
using JWT.Models;
using JWT.Repositories.Contracts;
using JWT.Services.Contracts;

namespace JWT.Services
{
    public class UserService : IUserService
    {
        private readonly IUserRepository _userRepository;

        public UserService(IUserRepository userRepository)
        {
            _userRepository = userRepository;
        }

        public async Task<List<UserResponse>> GetAllAsync()
        {
            var users = await _userRepository.GetAllAsync();

            return users.Select(MapToResponse).ToList();
        }

        public async Task<UserResponse> GetByIdAsync(int id)
        {
            var user = await _userRepository.GetByIdAsync(id);

            if (user == null)
                throw new Exception("Không tìm thấy user.");

            return MapToResponse(user);
        }

        public async Task<UserResponse> UpdateAsync(int id, UpdateUserRequest request)
        {
            var user = await _userRepository.GetByIdAsync(id);

            if (user == null)
                throw new Exception("Không tìm thấy user.");

            var email = request.Email.Trim().ToLower();
            var username = request.Username.Trim();

            if (await _userRepository.EmailExistsAsync(email, id))
                throw new Exception("Email đã tồn tại.");

            if (await _userRepository.UsernameExistsAsync(username, id))
                throw new Exception("Username đã tồn tại.");

            if (!await _userRepository.RoleExistsAsync(request.RoleId))
                throw new Exception("Role không tồn tại.");

            user.FullName = request.FullName.Trim();
            user.Email = email;
            user.Username = username;
            user.AvatarUrl = request.ProfileImageUrl;
            user.IsActive = request.IsActive;
            user.RoleId = request.RoleId;
            user.UpdatedAt = DateTime.UtcNow;

            if (!string.IsNullOrWhiteSpace(request.Password))
                user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);

            await _userRepository.SaveChangesAsync();

            return MapToResponse(user);
        }

        public async Task<string> SoftDeleteAsync(int id)
        {
            var user = await _userRepository.GetByIdAsync(id);

            if (user == null)
                throw new Exception("Không tìm thấy user.");

            user.IsDeleted = true;
            user.UpdatedAt = DateTime.UtcNow;

            await _userRepository.SaveChangesAsync();

            return "Xóa user thành công.";
        }

        private static UserResponse MapToResponse(User user)
        {
            return new UserResponse
            {
                UserId = user.UserId,
                FullName = user.FullName,
                Email = user.Email,
                Username = user.Username,
                ProfileImageUrl = user.AvatarUrl,
                IsActive = user.IsActive,
                IsEmailVerified = user.IsEmailVerified,
                RoleId = user.RoleId,
                Role = user.Role?.RoleName ?? string.Empty,
                CreatedAt = user.CreatedAt,
                UpdatedAt = user.UpdatedAt
            };
        }
    }
}
