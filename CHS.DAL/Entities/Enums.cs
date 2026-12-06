namespace CHS.DAL.Entities
{
    public enum Term
    {
        Fall = 1,
        Spring = 2,
        Summer = 3
    }

    public enum StudentStatus
    {
        Active = 1,
        Suspended = 2,
        Dismissed = 3,
        Graduated = 4,
        Withdrawn = 5
    }

    public enum InstructorRank
    {
        Professor = 1,
        AssociateProfessor = 2,
        AssistantProfessor = 3,
        Lecturer = 4,
        TeachingAssistant = 5
    }

    public enum RequisiteType
    {
        /// <summary>Must be passed before enrolling.</summary>
        Prerequisite = 1,

        /// <summary>Must be passed before, or taken in the same semester.</summary>
        Corequisite = 2
    }

    public enum CourseCategory
    {
        Mandatory = 1,
        Elective = 2
    }

    public enum MeetingType
    {
        Lecture = 1,
        Lab = 2,
        Tutorial = 3
    }

    public enum EnrollmentStatus
    {
        /// <summary>Seat held, waiting for the academic advisor to approve.</summary>
        PendingApproval = 1,
        Registered = 2,
        /// <summary>Removed before the add/drop deadline; does not appear on the transcript.</summary>
        Dropped = 3,
        /// <summary>Removed after add/drop and before the withdraw deadline; shows as W.</summary>
        Withdrawn = 4,
        Rejected = 5,
        /// <summary>Grade published.</summary>
        Completed = 6
    }

    /// <summary>Workflow of a section's grades: instructor drafts and submits, department head approves, registrar publishes.</summary>
    public enum GradeStatus
    {
        NotEntered = 0,
        Draft = 1,
        Submitted = 2,
        Approved = 3,
        Published = 4
    }

    public enum LetterGrade
    {
        APlus = 1,
        A = 2,
        AMinus = 3,
        BPlus = 4,
        B = 5,
        BMinus = 6,
        CPlus = 7,
        C = 8,
        CMinus = 9,
        DPlus = 10,
        D = 11,
        DMinus = 12,
        F = 13,
        /// <summary>Withdrawn.</summary>
        W = 14,
        /// <summary>Incomplete.</summary>
        I = 15,
        /// <summary>Pass in a pass/fail course (summer training): earns no hours and doesn't count in the GPA.</summary>
        P = 16,
        /// <summary>Not passed in a pass/fail course.</summary>
        NP = 17
    }

    /// <summary>The secondary-school track a student was admitted from (bylaw art. 1).</summary>
    public enum SecondaryTrack
    {
        Mathematics = 1,
        /// <summary>Science-track students must pass the program's Math 2 course before level 2 courses.</summary>
        Science = 2
    }

    /// <summary>How a section is taught (bylaw art. 7).</summary>
    public enum DeliveryMode
    {
        FaceToFace = 1,
        /// <summary>60-70% face to face, the rest online.</summary>
        Hybrid = 2
    }

    public enum AcademicStanding
    {
        Good = 1,
        DeansList = 2,
        Probation = 3,
        FinalWarning = 4,
        Dismissed = 5
    }

    public enum WaitlistStatus
    {
        Waiting = 1,
        Enrolled = 2,
        Cancelled = 3,
        Skipped = 4
    }

    public enum HoldType
    {
        Financial = 1,
        Disciplinary = 2,
        Administrative = 3,
        Library = 4
    }
}
