using JobDrop.Application.Common;
using JobDrop.Application.Contracts.Persistence;
using JobDrop.Application.Features.RecruiterReview.Commands;
using JobDrop.Domain.Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace JobDrop.Application.Features.RecruiterReview.Handlers;

public sealed class ShortlistDropHandler : IRequestHandler<ShortlistDropCommand, bool>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IResourceAuthorizer _authorizer;

    public ShortlistDropHandler(
        IApplicationDbContext context,
        ICurrentUser currentUser,
        IResourceAuthorizer authorizer)
    {
        _context = context;
        _currentUser = currentUser;
        _authorizer = authorizer;
    }

    public async Task<bool> Handle(ShortlistDropCommand request, CancellationToken ct)
    {
        var app = await _context.Applications
            .FirstOrDefaultAsync(a => a.Id == request.DropId, ct)
            ?? throw new NotFoundException("Drop not found");

        // S-03: Resource-level authorization (IDOR/BOLA prevention)
        if (!_currentUser.UserId.HasValue || !await _authorizer.CanManageCompanyAsync(_currentUser.UserId.Value, app.CompanyId, _currentUser.Roles, ct))
        {
            throw new NotFoundException("Drop not found");
        }

        app.Shortlist();
        await _context.SaveChangesAsync(ct);
        return true;
    }
}
