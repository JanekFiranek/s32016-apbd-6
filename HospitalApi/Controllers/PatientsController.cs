using HospitalApi.DTOs;
using HospitalApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PatientsController : ControllerBase
{
    private readonly HospitalContext _context;

    public PatientsController(HospitalContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> GetPatients([FromQuery] string? search)
    {
        var query = _context.Patients
            .Include(p => p.Admissions)
            .ThenInclude(a => a.Ward)
            .Include(p => p.BedAssignments)
            .ThenInclude(ba => ba.Bed)
            .ThenInclude(b => b.BedType)
            .Include(p => p.BedAssignments)
            .ThenInclude(ba => ba.Bed)
            .ThenInclude(b => b.Room)
            .ThenInclude(r => r.Ward)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchPattern = $"%{search}%";
            query = query.Where(p =>
                EF.Functions.Like(p.FirstName, searchPattern) ||
                EF.Functions.Like(p.LastName, searchPattern));
        }

        var patients = await query.ToListAsync();

        var result = patients.Select(p => new PatientDto
        {
            Pesel = p.Pesel,
            FirstName = p.FirstName,
            LastName = p.LastName,
            Age = p.Age,
            Sex = p.Sex ? "M" : "F",
            Admissions = p.Admissions.Select(a => new AdmissionDto
            {
                Id = a.Id,
                AdmissionDate = a.AdmissionDate,
                DischargeDate = a.DischargeDate,
                Ward = new WardDto
                {
                    Id = a.Ward.Id,
                    Name = a.Ward.Name,
                    Description = a.Ward.Description
                }
            }).ToList(),
            BedAssignments = p.BedAssignments.Select(ba => new BedAssignmentDto
            {
                Id = ba.Id,
                From = ba.From,
                To = ba.To,
                Bed = new BedDto
                {
                    Id = ba.Bed.Id,
                    BedType = new BedTypeDto
                    {
                        Id = ba.Bed.BedType.Id,
                        Name = ba.Bed.BedType.Name,
                        Description = ba.Bed.BedType.Description
                    },
                    Room = new RoomDto
                    {
                        Id = ba.Bed.Room.Id,
                        HasTv = ba.Bed.Room.HasTv,
                        Ward = new WardDto
                        {
                            Id = ba.Bed.Room.Ward.Id,
                            Name = ba.Bed.Room.Ward.Name,
                            Description = ba.Bed.Room.Ward.Description
                        }
                    }
                }
            }).ToList()
        }).ToList();

        return Ok(result);
    }

    [HttpPost("{pesel}/bedassignments")]
    public async Task<IActionResult> AssignBed(string pesel, [FromBody] PostBedAssignmentDto request)
    {
        var patient = await _context.Patients.FirstOrDefaultAsync(p => p.Pesel == pesel);
        if (patient == null) return NotFound($"Pacjent z numerem PESEL {pesel} nie zostal znaleziony");

        var availableBed = await _context.Beds
            .Where(b => b.BedType.Name == request.BedType && b.Room.Ward.Name == request.Ward)
            .Where(b => !b.BedAssignments.Any(ba =>
                (request.To == null || ba.From < request.To) && (ba.To == null || ba.To > request.From)))
            .FirstOrDefaultAsync();

        if (availableBed == null)
            return NotFound(
                $"brak wolnego lozka typu '{request.BedType}' na oddziale '{request.Ward}' w podanym okresie czasu");

        var newAssignment = new BedAssignment
        {
            PatientPesel = pesel,
            BedId = availableBed.Id,
            From = request.From,
            To = request.To
        };

        _context.BedAssignments.Add(newAssignment);
        await _context.SaveChangesAsync();

        return Created("", new { newAssignment.Id });
    }
}