using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CivicPulse.Application.Dtos;
using CivicPulse.Domain.Enums;
using CivicPulse.IntegrationTests.Infrastructure;

namespace CivicPulse.IntegrationTests;

public sealed class IssueDiscoveryTests(CivicPulseApiFactory factory) : IClassFixture<CivicPulseApiFactory>
{
    [Fact]
    public async Task Duplicate_detection_flags_nearby_similar_reports_and_ignores_far_different_or_rejected_ones()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;

        const string title = "Deep pothole on Galle Road near the public library";
        const string description = "A large deep pothole has opened on Galle Road in front of the public library and is damaging passing vehicles.";
        const double latitude = 6.9101;
        const double longitude = 79.8501;

        var original = await actors.ReportIssueAsync(
            actors.Citizen,
            title,
            description,
            categoryId: actors.CategoryId,
            latitude: latitude,
            longitude: longitude,
            address: "Galle Road, Colombo 03");
        Assert.Empty(original.PossibleDuplicates);

        // --- Pre-submission check: near + same category + similar wording ----------
        var check = await client.PostJsonAsync("/api/v1/issues/check-duplicates", new
        {
            categoryId = actors.CategoryId,
            latitude,
            longitude,
            title = "Deep pothole on Galle Road near public library",
            description = "A large deep pothole has opened on Galle Road in front of the public library and is damaging passing vehicles."
        }, actors.OtherCitizen.AccessToken);
        var candidates = await check.ExpectAsync<List<DuplicateCandidateDto>>(HttpStatusCode.OK);
        var match = Assert.Single(candidates);
        Assert.Equal(original.Issue.Id, match.IssueId);
        Assert.Equal(original.Issue.ReferenceNumber, match.ReferenceNumber);
        Assert.Equal(title, match.Title);
        Assert.True(match.DistanceMeters < 1, $"Expected the same coordinates to be ~0 m apart but was {match.DistanceMeters} m.");
        Assert.True(match.SimilarityScore >= 0.45, $"Expected a similarity >= 0.45 but was {match.SimilarityScore}.");
        Assert.Equal("Galle Road, Colombo 03", match.Address);

        // Same text but ~9 km away is not a duplicate.
        var far = await client.PostJsonAsync("/api/v1/issues/check-duplicates", new
        {
            categoryId = actors.CategoryId,
            latitude = 6.9901,
            longitude = 79.8501,
            title,
            description
        }, actors.OtherCitizen.AccessToken);
        Assert.Empty(await far.ExpectAsync<List<DuplicateCandidateDto>>(HttpStatusCode.OK));

        // Same place and text but a different category is not a duplicate.
        var differentCategory = await client.PostJsonAsync("/api/v1/issues/check-duplicates", new
        {
            categoryId = actors.OtherCategoryId,
            latitude,
            longitude,
            title,
            description
        }, actors.OtherCitizen.AccessToken);
        Assert.Empty(await differentCategory.ExpectAsync<List<DuplicateCandidateDto>>(HttpStatusCode.OK));

        // Nearby same-category but unrelated wording is not flagged.
        var unrelated = await client.PostJsonAsync("/api/v1/issues/check-duplicates", new
        {
            categoryId = actors.CategoryId,
            latitude = latitude + 0.0002,
            longitude = longitude + 0.0002,
            title = "Overgrown tree branches blocking the pedestrian crossing",
            description = "Tree branches hang low over the zebra crossing and make it impossible to see approaching traffic."
        }, actors.OtherCitizen.AccessToken);
        Assert.Empty(await unrelated.ExpectAsync<List<DuplicateCandidateDto>>(HttpStatusCode.OK));

        // Validation and bad requests on the pre-submission endpoint.
        await (await client.PostJsonAsync("/api/v1/issues/check-duplicates", new { categoryId = actors.CategoryId, latitude = 200, longitude, title, description }, actors.Citizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "Validation");
        await (await client.PostJsonAsync("/api/v1/issues/check-duplicates", new { categoryId = Guid.NewGuid(), latitude, longitude, title, description }, actors.Citizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.BadRequest, "category");
        await (await client.PostJsonAsync("/api/v1/issues/check-duplicates", new { categoryId = actors.CategoryId, latitude, longitude, title, description }))
            .ExpectProblemAsync(HttpStatusCode.Unauthorized);

        // --- Creating a similar report nearby returns the candidate advisory only ---
        var similar = await actors.ReportIssueAsync(
            actors.OtherCitizen,
            "Deep pothole on Galle Road near public library",
            "A large deep pothole has opened on Galle Road in front of the public library and is damaging passing vehicles.",
            categoryId: actors.CategoryId,
            latitude: latitude + 0.0003,
            longitude: longitude - 0.0002,
            address: "Galle Road, Colombo 03");
        Assert.NotEqual(original.Issue.Id, similar.Issue.Id);
        Assert.Equal(IssueStatus.Submitted, similar.Issue.Status);
        var suggested = Assert.Single(similar.PossibleDuplicates);
        Assert.Equal(original.Issue.Id, suggested.IssueId);
        Assert.DoesNotContain(similar.PossibleDuplicates, candidate => candidate.IssueId == similar.Issue.Id);
        Assert.True(suggested.DistanceMeters is > 0 and < 150, $"Distance was {suggested.DistanceMeters} m.");

        // Access to the duplicates endpoint: reporter yes, outsider no, admin yes.
        var reporterView = await client.GetAsync($"/api/v1/issues/{similar.Issue.Id}/duplicates", actors.OtherCitizen.AccessToken);
        var reporterCandidates = await reporterView.ExpectAsync<List<DuplicateCandidateDto>>(HttpStatusCode.OK);
        Assert.Contains(reporterCandidates, candidate => candidate.IssueId == original.Issue.Id);

        await (await client.GetAsync($"/api/v1/issues/{similar.Issue.Id}/duplicates", actors.Citizen.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.Forbidden);
        var adminView = await client.GetAsync($"/api/v1/issues/{similar.Issue.Id}/duplicates", actors.Admin.AccessToken);
        var adminCandidates = await adminView.ExpectAsync<List<DuplicateCandidateDto>>(HttpStatusCode.OK);
        Assert.DoesNotContain(adminCandidates, candidate => candidate.IssueId == similar.Issue.Id);
        await (await client.GetAsync($"/api/v1/issues/{Guid.NewGuid()}/duplicates", actors.Admin.AccessToken))
            .ExpectProblemAsync(HttpStatusCode.NotFound);

        // --- Rejected issues are no longer offered as open duplicates ----------------
        await actors.ChangeStatusAsync(original.Issue.Id, "Rejected", actors.Admin, "Duplicate of scheduled repair work");
        var afterRejection = await client.PostJsonAsync("/api/v1/issues/check-duplicates", new
        {
            categoryId = actors.CategoryId,
            latitude,
            longitude,
            title,
            description
        }, actors.OtherCitizen.AccessToken);
        var remaining = await afterRejection.ExpectAsync<List<DuplicateCandidateDto>>(HttpStatusCode.OK);
        Assert.DoesNotContain(remaining, candidate => candidate.IssueId == original.Issue.Id);

        var third = await actors.ReportIssueAsync(
            actors.Citizen,
            title,
            description,
            categoryId: actors.CategoryId,
            latitude,
            longitude,
            address: "Galle Road, Colombo 03");
        Assert.DoesNotContain(third.PossibleDuplicates, candidate => candidate.IssueId == original.Issue.Id);
        Assert.Contains(third.PossibleDuplicates, candidate => candidate.IssueId == similar.Issue.Id);
    }

    [Fact]
    public async Task Community_map_rounds_coordinates_excludes_rejected_issues_and_supports_filters()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;

        const double latitude = 6.8614;
        const double longitude = 79.9014;

        var visible = await actors.ReportIssueAsync(
            actors.Citizen,
            "Blocked storm drain on Hospital Road",
            "The storm drain on Hospital Road is completely blocked with leaves and rubbish and floods the road every time it rains.",
            latitude: latitude,
            longitude: longitude,
            address: "Hospital Road, Kalubowila");

        var rejected = await actors.ReportIssueAsync(
            actors.Citizen,
            "Faded road marking on Hospital Road",
            "The pedestrian crossing marking on Hospital Road has faded completely and drivers cannot see it any more.",
            latitude: latitude + 0.0010,
            longitude: longitude + 0.0010,
            address: "Hospital Road, Kalubowila");
        await actors.ChangeStatusAsync(rejected.Issue.Id, "Rejected", actors.Admin, "Not a civic maintenance matter");

        // Any authenticated user may view the community map.
        await (await client.GetAsync("/api/v1/issues/map")).ExpectProblemAsync(HttpStatusCode.Unauthorized);

        var mapResponse = await client.GetAsync("/api/v1/issues/map", actors.OtherCitizen.AccessToken);
        var map = await mapResponse.ExpectAsync<IssueMapDto>(HttpStatusCode.OK);

        // The exact reporting coordinates are never projected: they are rounded to 3 decimals (~110 m).
        var point = Assert.Single(map.Points, candidate => candidate.Id == visible.Issue.Id);
        Assert.Equal(Math.Round(latitude, 3), point.Latitude, 6);
        Assert.Equal(Math.Round(longitude, 3), point.Longitude, 6);
        Assert.NotEqual(latitude, point.Latitude);
        Assert.NotEqual(longitude, point.Longitude);
        Assert.Equal(visible.Issue.ReferenceNumber, point.ReferenceNumber);
        Assert.Equal(actors.CategoryName, point.CategoryName);
        Assert.Equal(IssueStatus.Submitted, point.Status);
        Assert.Equal(IssuePriority.Medium, point.Priority);

        // Rejected issues never appear on the public map.
        Assert.DoesNotContain(map.Points, candidate => candidate.Id == rejected.Issue.Id);

        // Density cells aggregate the rounded points onto a coarser (~1.1 km) grid.
        var cell = Assert.Single(map.DensityCells, candidate =>
            Math.Abs(candidate.Latitude - Math.Round(point.Latitude, 2)) < 1e-9
            && Math.Abs(candidate.Longitude - Math.Round(point.Longitude, 2)) < 1e-9);
        Assert.True(cell.Count >= 1);
        Assert.Equal(map.Points.Count, map.DensityCells.Sum(candidate => candidate.Count));
        Assert.True(map.TotalCount >= map.Points.Count);

        // Filters: category/status match, wrong status does not.
        var matching = await (await client.GetAsync(
                $"/api/v1/issues/map?categoryId={actors.CategoryId}&status=Submitted", actors.Citizen.AccessToken))
            .ExpectAsync<IssueMapDto>(HttpStatusCode.OK);
        Assert.Contains(matching.Points, candidate => candidate.Id == visible.Issue.Id);
        Assert.All(matching.Points, candidate => Assert.Equal(actors.CategoryId, candidate.CategoryId));

        var wrongStatus = await (await client.GetAsync("/api/v1/issues/map?status=Resolved", actors.Citizen.AccessToken))
            .ExpectAsync<IssueMapDto>(HttpStatusCode.OK);
        Assert.DoesNotContain(wrongStatus.Points, candidate => candidate.Id == visible.Issue.Id);

        var otherCategory = await (await client.GetAsync($"/api/v1/issues/map?categoryId={actors.OtherCategoryId}", actors.Citizen.AccessToken))
            .ExpectAsync<IssueMapDto>(HttpStatusCode.OK);
        Assert.DoesNotContain(otherCategory.Points, candidate => candidate.Id == visible.Issue.Id);

        // Once triaged and assigned, the issue is still on the map with its updated status.
        await actors.ChangeStatusAsync(visible.Issue.Id, "UnderReview", actors.Manager);
        await actors.ChangeStatusAsync(visible.Issue.Id, "Approved", actors.Manager);
        await actors.AssignAsync(visible.Issue);
        var assignedMap = await (await client.GetAsync("/api/v1/issues/map?status=Assigned", actors.Citizen.AccessToken))
            .ExpectAsync<IssueMapDto>(HttpStatusCode.OK);
        var assignedPoint = Assert.Single(assignedMap.Points, candidate => candidate.Id == visible.Issue.Id);
        Assert.Equal(IssueStatus.Assigned, assignedPoint.Status);
        Assert.Equal(Math.Round(latitude, 3), assignedPoint.Latitude, 6);
    }

    [Fact]
    public async Task Image_uploads_validate_type_extension_magic_bytes_and_limits_and_never_keep_orphaned_files()
    {
        var actors = await WorkflowActors.CreateAsync(factory);
        var client = actors.Client;

        var created = await actors.ReportIssueAsync(
            actors.Citizen,
            "Broken bench at the community playground",
            "The wooden bench at the community playground has collapsed in the middle and the exposed nails are dangerous for children.",
            latitude: 6.8801,
            longitude: 79.8801,
            address: "Playground Road, Nugegoda");
        var issueId = created.Issue.Id;
        var issueFolder = Path.Combine(factory.UploadRoot, "issues", issueId.ToString("N"));

        // --- Valid PNG upload ---------------------------------------------------
        using (var form = TestApi.CreateFileForm(("photo.png", "image/png", TestApi.ImageBytes.Png())))
        {
            var upload = await client.PostMultipartAsync($"/api/v1/issues/{issueId}/images", form, actors.Citizen.AccessToken);
            var detail = await upload.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
            var image = Assert.Single(detail.Images);
            Assert.Equal("photo.png", image.OriginalFileName);
            Assert.Equal("image/png", image.ContentType);
            Assert.Equal(TestApi.ImageBytes.Png().Length, image.SizeBytes);
            Assert.StartsWith($"/uploads/issues/{issueId:N}/", image.Url);
            Assert.EndsWith(".png", image.Url);
            Assert.DoesNotContain("photo", image.Url, StringComparison.OrdinalIgnoreCase);

            // The stored name is server-generated and the file really exists under the configured upload root.
            var storedName = image.Url.Split('/')[^1];
            Assert.True(Guid.TryParseExact(Path.GetFileNameWithoutExtension(storedName), "N", out _), "Stored file name must be a server-generated GUID.");
            Assert.True(File.Exists(Path.Combine(issueFolder, storedName)));

            // Uploaded evidence is served back from /uploads as a static file.
            using var download = await factory.CreateClient().GetAsync(image.Url);
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal("image/png", download.Content.Headers.ContentType?.MediaType);
            var downloadedBytes = await download.Content.ReadAsByteArrayAsync();
            Assert.Equal(TestApi.ImageBytes.Png(), downloadedBytes);
        }

        // Uploading images does not bump the optimistic-concurrency version or alter workflow state.
        var stillSubmitted = await client.GetIssueAsync(actors.Citizen.AccessToken, issueId);
        Assert.Equal(IssueStatus.Submitted, stillSubmitted.Status);
        Assert.Single(stillSubmitted.Images);

        // --- Valid JPEG + WebP in one request (named with a traversal attempt) ----
        using (var form = TestApi.CreateFileForm(
                   ("../../evidence.jpg", "image/jpeg", TestApi.ImageBytes.Jpeg()),
                   ("snapshot.webp", "image/webp", TestApi.ImageBytes.Webp())))
        {
            var upload = await client.PostMultipartAsync($"/api/v1/issues/{issueId}/images", form, actors.Citizen.AccessToken);
            var detail = await upload.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
            Assert.Equal(3, detail.Images.Count);
            var jpeg = Assert.Single(detail.Images, image => image.ContentType == "image/jpeg");
            Assert.EndsWith(".jpg", jpeg.Url);
            Assert.Equal("evidence.jpg", jpeg.OriginalFileName);
            Assert.DoesNotContain("..", jpeg.Url);
            var webp = Assert.Single(detail.Images, image => image.ContentType == "image/webp");
            Assert.EndsWith(".webp", webp.Url);
            Assert.All(detail.Images, image => Assert.StartsWith($"/uploads/issues/{issueId:N}/", image.Url));
        }

        var filesAfterValidUploads = Directory.GetFiles(issueFolder).Length;
        Assert.Equal(3, filesAfterValidUploads);

        // --- Rejections keep the database and filesystem untouched ------------------
        async Task ExpectRejectedAsync((string FileName, string ContentType, byte[] Bytes)[] files, HttpStatusCode status, string messagePart, string? bearer = null, Guid? targetIssueId = null)
        {
            using var form = TestApi.CreateFileForm(files);
            var response = await client.PostMultipartAsync($"/api/v1/issues/{targetIssueId ?? issueId}/images", form, bearer ?? actors.Citizen.AccessToken);
            await response.ExpectProblemAsync(status, messagePart);
        }

        // Magic bytes do not match the declared type.
        await ExpectRejectedAsync([("fake.png", "image/png", TestApi.ImageBytes.PlainText())], HttpStatusCode.BadRequest, "not a valid JPEG, PNG or WebP");
        // Declared content type is not an allowed image type.
        await ExpectRejectedAsync([("notes.txt", "text/plain", TestApi.ImageBytes.PlainText())], HttpStatusCode.BadRequest, "unsupported file type");
        // Extension is inconsistent with the declared type.
        await ExpectRejectedAsync([("photo.jpg", "image/png", TestApi.ImageBytes.Png())], HttpStatusCode.BadRequest, "does not match its declared type");
        // A PNG payload masquerading as JPEG is caught by the magic byte check too.
        await ExpectRejectedAsync([("photo.jpg", "image/jpeg", TestApi.ImageBytes.Png())], HttpStatusCode.BadRequest, "does not match its declared type");
        // Empty files are rejected.
        await ExpectRejectedAsync([("empty.png", "image/png", [])], HttpStatusCode.BadRequest, "empty");

        // A valid file followed by an invalid one in the same batch must be rolled back and cleaned up.
        await ExpectRejectedAsync(
            [("good.png", "image/png", TestApi.ImageBytes.Png()), ("bad.png", "image/png", TestApi.ImageBytes.PlainText())],
            HttpStatusCode.BadRequest,
            "not a valid JPEG, PNG or WebP");

        // Exceeding the per-issue image limit (default 5) is rejected before anything is stored.
        await ExpectRejectedAsync(
            [("four.png", "image/png", TestApi.ImageBytes.Png()), ("five.png", "image/png", TestApi.ImageBytes.Png()), ("six.png", "image/png", TestApi.ImageBytes.Png())],
            HttpStatusCode.BadRequest,
            "at most 5 images");

        // Authorization and missing resources.
        await ExpectRejectedAsync([("intruder.png", "image/png", TestApi.ImageBytes.Png())], HttpStatusCode.Forbidden, "permission", actors.OtherCitizen.AccessToken);
        await ExpectRejectedAsync([("ghost.png", "image/png", TestApi.ImageBytes.Png())], HttpStatusCode.NotFound, "not found", actors.Admin.AccessToken, Guid.NewGuid());

        // Nothing was persisted or left behind by any of the failed requests.
        Assert.Equal(filesAfterValidUploads, Directory.GetFiles(issueFolder).Length);
        var final = await client.GetIssueAsync(actors.Citizen.AccessToken, issueId);
        Assert.Equal(3, final.Images.Count);

        // An assigned staff member can attach evidence photos once the issue is assigned to them.
        await actors.ChangeStatusAsync(issueId, "UnderReview", actors.Manager);
        await actors.ChangeStatusAsync(issueId, "Approved", actors.Manager);
        await actors.AssignAsync(created.Issue);
        using (var form = TestApi.CreateFileForm(("repair.jpg", "image/jpeg", TestApi.ImageBytes.Jpeg())))
        {
            var upload = await client.PostMultipartAsync($"/api/v1/issues/{issueId}/images", form, actors.Staff.AccessToken);
            var detail = await upload.ExpectAsync<IssueDetailDto>(HttpStatusCode.OK);
            Assert.Equal(4, detail.Images.Count);
            Assert.Contains(detail.Images, image => image.OriginalFileName == "repair.jpg");
        }

        // The reporter can no longer upload once the issue is assigned, but can still see the images.
        await ExpectRejectedAsync([("late.png", "image/png", TestApi.ImageBytes.Png())], HttpStatusCode.Forbidden, "current state");
    }
}
