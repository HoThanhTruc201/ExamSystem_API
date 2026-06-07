using JWT.DTOs.Exam;
using JWT.Exceptions;
using JWT.Models;
using JWT.Repositories.Contracts;
using JWT.Services.Contracts;

namespace JWT.Services
{
    public class ExamService : IExamService
    {
        private const string DraftStatus = "Draft";
        private const string PublishedStatus = "Published";
        private const string ClosedStatus = "Closed";

        private readonly IExamRepository _examRepository;

        public ExamService(IExamRepository examRepository)
        {
            _examRepository = examRepository;
        }

        public async Task<PagedResultDto<ExamResponseDto>> GetExamsAsync(
            ExamFilterRequestDto filter,
            string? currentUserId,
            string? currentUserRole)
        {
            var (_, role) = GetCurrentUser(currentUserId, currentUserRole);

            if (filter.PageNumber <= 0 || filter.PageSize <= 0)
            {
                throw new BadRequestException("PageNumber va PageSize phai lon hon 0.");
            }

            var userId = int.Parse(currentUserId!);

            return role switch
            {
                "Admin" => await _examRepository.GetPagedExamsAsync(
                    filter,
                    teacherId: null,
                    includeAll: true,
                    publishedOnly: false),

                "Teacher" => await _examRepository.GetPagedExamsAsync(
                    filter,
                    teacherId: userId,
                    includeAll: false,
                    publishedOnly: false),

                "Student" => await GetPublishedExamsForStudentAsync(filter),

                _ => throw new ForbiddenException("Vai tro nguoi dung khong hop le.")
            };
        }

        public async Task<ExamResponseDto> GetExamByIdAsync(
            int examId,
            string? currentUserId,
            string? currentUserRole)
        {
            var (userId, role) = GetCurrentUser(currentUserId, currentUserRole);
            var exam = await GetExistingExamDtoAsync(examId);

            return role switch
            {
                "Admin" => exam,
                "Teacher" => await GetExamForTeacherAsync(exam, userId),
                "Student" => GetExamForStudent(exam),
                _ => throw new ForbiddenException("Vai tro nguoi dung khong hop le.")
            };
        }

        public async Task<ExamResponseDto> CreateExamAsync(
            ExamCreateDto request,
            string? currentUserId,
            string? currentUserRole)
        {
            var (teacherId, role) = GetCurrentUser(currentUserId, currentUserRole);

            if (role != "Teacher")
            {
                throw new ForbiddenException("Chi giao vien moi duoc tao de thi.");
            }

            ValidateExamData(request);
            await EnsureExamNameIsUniqueAsync(request.ExamName);
            await EnsureTeacherAssignedToSubjectAsync(teacherId, request.SubjectId);

            var exam = new Exam
            {
                SubjectId = request.SubjectId,
                TeacherId = teacherId,
                ExamName = request.ExamName.Trim(),
                Description = request.Description,
                ExamImageUrl = request.ExamImageUrl,
                DurationMinutes = request.DurationMinutes,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                TotalScore = request.TotalScore,
                PassingScore = request.PassingScore,
                MaxAttempts = request.MaxAttempts,
                IsPrivate = request.IsPrivate,
                AccessCode = request.AccessCode,
                ShuffleQuestions = request.ShuffleQuestions,
                ShowAnswerAfterSubmit = request.ShowAnswerAfterSubmit,
                Status = DraftStatus,
                IsDeleted = false,
                CreatedBy = teacherId,
                CreatedAt = DateTime.Now
            };

            return await _examRepository.AddExamAsync(exam);
        }

        public async Task<ExamResponseDto> UpdateExamAsync(
            int examId,
            ExamUpdateDto request,
            string? currentUserId,
            string? currentUserRole)
        {
            var (teacherId, role) = GetCurrentUser(currentUserId, currentUserRole);

            if (role != "Teacher")
            {
                throw new ForbiddenException("Chi giao vien moi duoc cap nhat de thi.");
            }

            ValidateExamData(request);

            var exam = await GetExistingExamEntityAsync(examId);

            if (exam.TeacherId != teacherId)
            {
                throw new ForbiddenException("Giao vien chi duoc sua de thi do chinh minh tao.");
            }

            await EnsureExamNameIsUniqueAsync(request.ExamName, examId);
            await EnsureTeacherAssignedToSubjectAsync(teacherId, request.SubjectId);

            exam.SubjectId = request.SubjectId;
            exam.ExamName = request.ExamName.Trim();
            exam.Description = request.Description;
            exam.ExamImageUrl = request.ExamImageUrl;
            exam.DurationMinutes = request.DurationMinutes;
            exam.StartTime = request.StartTime;
            exam.EndTime = request.EndTime;
            exam.TotalScore = request.TotalScore;
            exam.PassingScore = request.PassingScore;
            exam.MaxAttempts = request.MaxAttempts;
            exam.IsPrivate = request.IsPrivate;
            exam.AccessCode = request.AccessCode;
            exam.ShuffleQuestions = request.ShuffleQuestions;
            exam.ShowAnswerAfterSubmit = request.ShowAnswerAfterSubmit;
            exam.UpdatedBy = teacherId;
            exam.UpdatedAt = DateTime.Now;

            return await _examRepository.UpdateExamAsync(exam);
        }

        public async Task DeleteExamAsync(
            int examId,
            string? currentUserId,
            string? currentUserRole)
        {
            var (teacherId, role) = GetCurrentUser(currentUserId, currentUserRole);
            var exam = await GetExistingExamEntityAsync(examId);

            if (role != "Teacher")
            {
                throw new ForbiddenException("Chi giao vien tao de thi moi duoc xoa de thi.");
            }

            EnsureTeacherOwnsExam(exam, teacherId);

            exam.IsDeleted = true;
            exam.Status = ClosedStatus;
            exam.UpdatedBy = teacherId;
            exam.UpdatedAt = DateTime.Now;

            await _examRepository.UpdateExamAsync(exam);
        }

        public async Task<ExamQuestionResponseDto> AddQuestionToExamAsync(
            int examId,
            AddExamQuestionDto request,
            string? currentUserId,
            string? currentUserRole)
        {
            var (teacherId, role) = GetCurrentUser(currentUserId, currentUserRole);

            if (role != "Teacher")
            {
                throw new ForbiddenException("Chi giao vien moi duoc them cau hoi vao de thi.");
            }

            var exam = await GetExistingExamEntityAsync(examId);
            EnsureTeacherOwnsExam(exam, teacherId);
            EnsureExamIsDraft(exam);

            var question = await _examRepository.GetQuestionByIdAsync(request.QuestionId);

            if (question == null)
            {
                throw new NotFoundException("Khong tim thay cau hoi.");
            }

            if (question.Status != PublishedStatus)
            {
                throw new BadRequestException("Chi duoc them cau hoi da duoc cong bo vao de thi.");
            }

            if (question.SubjectId != exam.SubjectId)
            {
                throw new BadRequestException("Cau hoi phai thuoc cung mon hoc voi de thi.");
            }

            if (await _examRepository.ExamQuestionExistsAsync(examId, request.QuestionId))
            {
                throw new ConflictException("Khong cho add trung question vao exam.");
            }

            var examQuestion = new ExamQuestion
            {
                ExamId = examId,
                QuestionId = request.QuestionId,
                QuestionOrder = request.QuestionOrder ?? await _examRepository.GetNextQuestionOrderAsync(examId),
                Score = request.Score ?? question.Score,
                CreatedAt = DateTime.Now
            };

            await _examRepository.AddExamQuestionAsync(examQuestion);

            var questions = await _examRepository.GetExamQuestionsAsync(examId);
            return questions.First(q => q.QuestionId == request.QuestionId);
        }

        public async Task RemoveQuestionFromExamAsync(
            int examId,
            int questionId,
            string? currentUserId,
            string? currentUserRole)
        {
            var (teacherId, role) = GetCurrentUser(currentUserId, currentUserRole);

            if (role != "Teacher")
            {
                throw new ForbiddenException("Chi giao vien moi duoc xoa cau hoi khoi de thi.");
            }

            var exam = await GetExistingExamEntityAsync(examId);
            EnsureTeacherOwnsExam(exam, teacherId);
            EnsureExamIsDraft(exam);

            var examQuestion = await _examRepository.GetExamQuestionAsync(examId, questionId);

            if (examQuestion == null)
            {
                throw new NotFoundException("Khong tim thay cau hoi trong de thi.");
            }

            await _examRepository.RemoveExamQuestionAsync(examQuestion);
        }

        public async Task<ExamResponseDto> PublishExamAsync(
            int examId,
            string? currentUserId,
            string? currentUserRole)
        {
            var (userId, role) = GetCurrentUser(currentUserId, currentUserRole);
            var exam = await GetExistingExamEntityAsync(examId);
            EnsureCanManageExamStatus(exam, userId, role);

            if (exam.Status != DraftStatus)
            {
                throw new BadRequestException("Chi de thi dang Draft moi duoc xuat ban.");
            }

            exam.Status = PublishedStatus;
            exam.UpdatedBy = userId;
            exam.UpdatedAt = DateTime.Now;

            return await _examRepository.UpdateExamAsync(exam);
        }

        public async Task<ExamResponseDto> CloseExamAsync(
            int examId,
            string? currentUserId,
            string? currentUserRole)
        {
            var (userId, role) = GetCurrentUser(currentUserId, currentUserRole);
            var exam = await GetExistingExamEntityAsync(examId);
            EnsureCanManageExamStatus(exam, userId, role);

            exam.Status = ClosedStatus;
            exam.UpdatedBy = userId;
            exam.UpdatedAt = DateTime.Now;

            return await _examRepository.UpdateExamAsync(exam);
        }

        public async Task<List<ExamQuestionResponseDto>> GetExamQuestionsAsync(
            int examId,
            string? currentUserId,
            string? currentUserRole)
        {
            var (userId, role) = GetCurrentUser(currentUserId, currentUserRole);
            var exam = await GetExistingExamDtoAsync(examId);

            _ = role switch
            {
                "Admin" => true,
                "Teacher" => await CanTeacherViewExamAsync(exam, userId),
                "Student" => CanStudentViewExamQuestions(exam),
                _ => throw new ForbiddenException("Vai tro nguoi dung khong hop le.")
            };

            var questions = await _examRepository.GetExamQuestionsAsync(examId);

            if (role == "Student")
            {
                HideCorrectAnswers(questions);
            }

            return questions;
        }

        private static (int UserId, string Role) GetCurrentUser(
            string? currentUserId,
            string? currentUserRole)
        {
            if (string.IsNullOrWhiteSpace(currentUserId) ||
                string.IsNullOrWhiteSpace(currentUserRole) ||
                !int.TryParse(currentUserId, out var userId))
            {
                throw new UnauthorizedException("Khong tim thay thong tin nguoi dung trong token.");
            }

            return (userId, currentUserRole.Trim());
        }

        private async Task<PagedResultDto<ExamResponseDto>> GetPublishedExamsForStudentAsync(
            ExamFilterRequestDto filter)
        {
            var result = await _examRepository.GetPagedExamsAsync(
                filter,
                teacherId: null,
                includeAll: true,
                publishedOnly: true);

            foreach (var exam in result.Items)
            {
                exam.AccessCode = null;
            }

            return result;
        }

        private async Task<ExamResponseDto> GetExistingExamDtoAsync(int examId)
        {
            return await _examRepository.GetExamByIdAsync(examId)
                ?? throw new NotFoundException("Khong tim thay de thi.");
        }

        private async Task<Exam> GetExistingExamEntityAsync(int examId)
        {
            return await _examRepository.GetExamEntityByIdAsync(examId)
                ?? throw new NotFoundException("Khong tim thay de thi.");
        }

        private static ExamResponseDto GetExamForStudent(ExamResponseDto exam)
        {
            if (exam.Status != PublishedStatus)
            {
                throw new ForbiddenException("Hoc sinh chi duoc xem de thi da duoc cong bo.");
            }

            exam.AccessCode = null;
            return exam;
        }

        private async Task<ExamResponseDto> GetExamForTeacherAsync(
            ExamResponseDto exam,
            int teacherId)
        {
            if (!await CanTeacherViewExamAsync(exam, teacherId))
            {
                throw new ForbiddenException("Giao vien khong co quyen xem de thi nay.");
            }

            return exam;
        }

        private async Task<bool> CanTeacherViewExamAsync(ExamResponseDto exam, int teacherId)
        {
            if (exam.TeacherId == teacherId)
            {
                return true;
            }

            return await _examRepository.IsTeacherAssignedToSubjectAsync(teacherId, exam.SubjectId);
        }

        private async Task EnsureTeacherAssignedToSubjectAsync(int teacherId, int subjectId)
        {
            if (!await _examRepository.IsTeacherAssignedToSubjectAsync(teacherId, subjectId))
            {
                throw new ForbiddenException("Giao vien chua duoc phan cong phu trach mon hoc nay.");
            }
        }

        private async Task EnsureExamNameIsUniqueAsync(string examName, int? excludedExamId = null)
        {
            if (await _examRepository.ExamNameExistsAsync(examName, excludedExamId))
            {
                throw new ConflictException("Ten de thi da ton tai.");
            }
        }

        private static void EnsureTeacherOwnsExam(Exam exam, int teacherId)
        {
            if (exam.TeacherId != teacherId)
            {
                throw new ForbiddenException("Giao vien chi duoc thao tac tren de thi do chinh minh tao.");
            }
        }

        private static void EnsureExamIsDraft(Exam exam)
        {
            if (exam.Status != DraftStatus)
            {
                throw new BadRequestException("Chi duoc thao tac cau hoi khi de thi dang Draft.");
            }
        }

        private static void EnsureCanManageExamStatus(Exam exam, int userId, string role)
        {
            _ = role switch
            {
                "Admin" => true,
                "Teacher" when exam.TeacherId == userId => true,
                "Teacher" => throw new ForbiddenException("Giao vien chi duoc thao tac tren de thi do chinh minh tao."),
                _ => throw new ForbiddenException("Vai tro nguoi dung khong hop le.")
            };
        }

        private static bool CanStudentViewExamQuestions(ExamResponseDto exam)
        {
            var now = DateTime.Now;

            if (exam.Status != PublishedStatus || now < exam.StartTime || now > exam.EndTime)
            {
                throw new ForbiddenException("Hoc sinh chi duoc xem cau hoi trong thoi gian lam bai.");
            }

            return true;
        }

        private static void ValidateExamData(ExamCreateDto request)
        {
            if (string.IsNullOrWhiteSpace(request.ExamName))
            {
                throw new BadRequestException("Ten de thi khong duoc de trong.");
            }

            if (request.StartTime >= request.EndTime)
            {
                throw new BadRequestException("StartTime phai nho hon EndTime.");
            }

            if (request.DurationMinutes <= 0)
            {
                throw new BadRequestException("DurationMinutes phai lon hon 0.");
            }

            if (request.PassingScore > request.TotalScore)
            {
                throw new BadRequestException("PassingScore khong duoc lon hon TotalScore.");
            }

            if (request.IsPrivate && string.IsNullOrWhiteSpace(request.AccessCode))
            {
                throw new BadRequestException("De thi Private bat buoc phai co AccessCode.");
            }
        }

        private static void ValidateExamData(ExamUpdateDto request)
        {
            ValidateExamData(new ExamCreateDto
            {
                SubjectId = request.SubjectId,
                ExamName = request.ExamName,
                Description = request.Description,
                ExamImageUrl = request.ExamImageUrl,
                DurationMinutes = request.DurationMinutes,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                TotalScore = request.TotalScore,
                PassingScore = request.PassingScore,
                MaxAttempts = request.MaxAttempts,
                IsPrivate = request.IsPrivate,
                AccessCode = request.AccessCode,
                ShuffleQuestions = request.ShuffleQuestions,
                ShowAnswerAfterSubmit = request.ShowAnswerAfterSubmit
            });
        }

        private static void HideCorrectAnswers(List<ExamQuestionResponseDto> questions)
        {
            foreach (var question in questions)
            {
                question.Explanation = null;

                foreach (var option in question.Options)
                {
                    option.IsCorrect = null;
                }
            }
        }
    }
}
