INSERT INTO [dbo].[MyUser]
(
    [Name],
    [NRIC],
    [Gender],
    [Address],
    [DOB],
    [CountryOfBirth],
    [Contact],
    [UniqueRFID],
    [Password],
    [Email]
)
VALUES
-- User 1
(
    'Brandon',
    'S9812345A',
    'M',
    'BLK 123 Tampines St 11',
    '1998-03-15 00:00:00',
    'Singapore',
    '91234567',
    '6A00493CACB3',
    '@Password123',
    'brandon.tan@email.com'
),

-- User 2
(
    'Cheryl',
    'S0023456B',
    'F',
    'BLK 456 Hougang Ave 8',
    '2000-07-22 00:00:00',
    'Singapore',
    '92345678',
    '6A0049753F69',
    '@Password456',
    'cheryl.lim@email.com'
),

-- User 3
(
    'Daniel',
    'T0123456C',
    'M',
    'BLK 789 Jurong West St 65',
    '2001-11-05 00:00:00',
    'Singapore',
    '93456789',
    '6A00494BC7AF',
    '@Password789',
    'daniel.ng@email.com'
);
